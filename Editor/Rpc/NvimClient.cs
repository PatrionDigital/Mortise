using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// A msgpack-RPC channel to a Neovim server over a Unix socket.
    /// <para>
    /// One reader thread decodes frames. Responses complete their request's task there
    /// (the task is created with <see cref="TaskCreationOptions.RunContinuationsAsynchronously"/>
    /// so no continuation runs on the reader); notifications are queued and handed out by
    /// <see cref="Drain"/>, which the session calls from <c>EditorApplication.update</c>.
    /// Nothing in this class touches Unity, so nothing here can throw out of a GUI pass.
    /// </para>
    /// </summary>
    internal sealed class NvimClient : IDisposable
    {
        internal int RequestTimeoutMs = 5000;

        private readonly Socket _socket;
        private readonly Thread _reader;
        private readonly ConcurrentQueue<(string method, object[] args)> _notifications = new ConcurrentQueue<(string, object[])>();
        private readonly ConcurrentDictionary<long, TaskCompletionSource<object>> _pending = new ConcurrentDictionary<long, TaskCompletionSource<object>>();
        private readonly object _sendLock = new object();
        private long _nextId;
        private volatile bool _connected;
        private volatile string _disconnectReason;
        private int _disposed;

        internal bool IsConnected => _connected;
        internal string DisconnectReason => _disconnectReason;

        private NvimClient(Socket socket)
        {
            _socket = socket;
            _connected = true;
            _reader = new Thread(ReadLoop) { IsBackground = true, Name = "Mortise nvim reader" };
            _reader.Start();
        }

        internal static NvimClient Connect(string socketPath, int connectTimeoutMs = 1000)
        {
            var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            try
            {
                // A Unix socket connect is immediate — the listener is there or ECONNREFUSED — so
                // the timeout is a guard, not an expectation. BeginConnect + wait keeps it bounded.
                IAsyncResult ar = socket.BeginConnect(new UnixDomainSocketEndPoint(socketPath), null, null);
                if (!ar.AsyncWaitHandle.WaitOne(connectTimeoutMs))
                    throw new SocketException((int)SocketError.TimedOut);
                socket.EndConnect(ar);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
            return new NvimClient(socket);
        }

        internal Task<object> Request(string method, params object[] args)
        {
            var tcs = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
            if (_disposed != 0 || !_connected)
            {
                tcs.SetException(new ObjectDisposedException("NvimClient", _disconnectReason ?? "not connected"));
                return tcs.Task;
            }
            long id = Interlocked.Increment(ref _nextId);
            _pending[id] = tcs;
            try
            {
                Send(new object[] { 0, id, method, args ?? new object[0] });
            }
            catch (Exception ex)
            {
                _pending.TryRemove(id, out _);
                tcs.TrySetException(ex);
                return tcs.Task;
            }
            var timer = new Timer(_ =>
            {
                if (_pending.TryRemove(id, out var late))
                    late.TrySetException(new TimeoutException("nvim did not answer " + method + " within " + RequestTimeoutMs + "ms"));
            }, null, RequestTimeoutMs, Timeout.Infinite);
            tcs.Task.ContinueWith(_ => timer.Dispose(), TaskContinuationOptions.ExecuteSynchronously);
            return tcs.Task;
        }

        internal void Notify(string method, params object[] args)
        {
            if (_disposed != 0 || !_connected) return;
            try { Send(new object[] { 2, method, args ?? new object[0] }); }
            catch (Exception ex) { Fail("send failed: " + ex.Message); }
        }

        internal int Drain(Action<string, object[]> onNotification)
        {
            int n = 0;
            while (_notifications.TryDequeue(out var item))
            {
                n++;
                onNotification(item.method, item.args);
            }
            return n;
        }

        private void Send(object frame)
        {
            byte[] bytes = MsgPack.Encode(frame);
            lock (_sendLock)
            {
                int sent = 0;
                while (sent < bytes.Length) sent += _socket.Send(bytes, sent, bytes.Length - sent, SocketFlags.None);
            }
        }

        private void ReadLoop()
        {
            var buffer = new byte[64 * 1024];
            var pending = new MemoryStream();
            try
            {
                while (_disposed == 0)
                {
                    int n = _socket.Receive(buffer);
                    if (n <= 0) { Fail("server closed the connection"); return; }
                    pending.Write(buffer, 0, n);

                    // ToArray(), not GetBuffer(): GetBuffer() exposes the stream's full internal
                    // capacity, which is bigger than its logical Length once it has grown, and a
                    // decode reading into that stale tail can walk offset past length.
                    byte[] data = pending.ToArray();
                    int length = data.Length;
                    int offset = 0;
                    while (offset < length)
                    {
                        object frame;
                        try { frame = MsgPack.Decode(data, ref offset); }
                        catch (MsgPackIncompleteException) { break; }   // wait for more bytes
                        Dispatch(frame);
                    }
                    if (offset > 0)
                    {
                        // Keep only the unconsumed tail.
                        var rest = new byte[length - offset];
                        Array.Copy(data, offset, rest, 0, rest.Length);
                        pending.SetLength(0);
                        pending.Write(rest, 0, rest.Length);
                    }
                }
            }
            catch (Exception ex) when (_disposed != 0) { Fail("disposed"); _ = ex; }
            catch (Exception ex) { Fail(ex.Message); }
        }

        private void Dispatch(object frame)
        {
            if (!(frame is object[] arr) || arr.Length < 3) return;
            long kind = arr[0] is long k ? k : -1;
            if (kind == 1 && arr.Length == 4)             // [1, msgid, error, result]
            {
                long id = (long)arr[1];
                if (!_pending.TryRemove(id, out var tcs)) return;
                if (arr[2] != null) tcs.TrySetException(new NvimRpcException(ErrorText(arr[2])));
                else tcs.TrySetResult(arr[3]);
            }
            else if (kind == 2)                            // [2, method, params]
            {
                _notifications.Enqueue(((string)arr[1], arr[2] as object[] ?? new object[0]));
            }
            // kind 0 would be a request FROM nvim; v1 makes none and ignores any.
        }

        private static string ErrorText(object error) =>
            error is object[] pair && pair.Length == 2 ? Convert.ToString(pair[1]) : Convert.ToString(error);

        private void Fail(string reason)
        {
            if (!_connected) return;
            _connected = false;
            _disconnectReason = reason;
            foreach (var id in new List<long>(_pending.Keys))
                if (_pending.TryRemove(id, out var tcs))
                    tcs.TrySetException(new ObjectDisposedException("NvimClient", reason));
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            Fail("disposed");
            try { _socket.Shutdown(SocketShutdown.Both); } catch { }
            _socket.Dispose();
        }
    }
}
