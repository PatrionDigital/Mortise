#if UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PatrionDigital.Mortise.Editor;

namespace PatrionDigital.Mortise.Tests
{
    public class NvimClientTests
    {
        private static T Await<T>(System.Threading.Tasks.Task<T> t, int ms = 5000)
        {
            Assert.IsTrue(t.Wait(ms), "request completed within " + ms + "ms");
            return t.Result;
        }

        private static List<(string method, object[] args)> DrainAll(NvimClient c, int waitMs = 2000)
        {
            var got = new List<(string, object[])>();
            ShellHarness.WaitUntil(() => { c.Drain((m, a) => got.Add((m, a))); return got.Count > 0; }, waitMs);
            return got;
        }

        [Test] public void ApiInfoRoundTripsOverTheUnixSocket()
        {
            using var nvim = NvimHarness.Start();
            using var client = NvimClient.Connect(nvim.Socket);
            var info = (object[])Await(client.Request("nvim_get_api_info"));
            Assert.That((long)info[0], Is.GreaterThan(0), "channel id");
            var meta = (Dictionary<object, object>)info[1];
            Assert.IsTrue(meta.ContainsKey("version"));
            Assert.IsTrue(client.IsConnected);
        }

        [Test] public void ErrorsFaultTheRequest()
        {
            using var nvim = NvimHarness.Start();
            using var client = NvimClient.Connect(nvim.Socket);
            var task = client.Request("nvim_no_such_method");
            var ex = Assert.Throws<System.AggregateException>(() => task.Wait(5000));
            Assert.IsInstanceOf<NvimRpcException>(ex.InnerException);
        }

        [Test] public void UiAttachDeliversResizeThenFlushAndInputRedrawsText()
        {
            using var nvim = NvimHarness.Start();
            using var client = NvimClient.Connect(nvim.Socket);
            Await(client.Request("nvim_ui_attach", 40, 10,
                new Dictionary<string, object> { ["rgb"] = true, ["ext_linegrid"] = true }));

            var first = DrainAll(client);
            var names = first.Where(n => n.method == "redraw")
                .SelectMany(n => n.args.Cast<object[]>()).Select(e => (string)e[0]).ToList();
            Assert.Contains("grid_resize", names);
            Assert.Contains("flush", names);
            Assert.Less(names.IndexOf("grid_resize"), names.LastIndexOf("flush"));

            Await(client.Request("nvim_input", "ihello<Esc>"));
            var later = DrainAll(client);
            var lines = later.Where(n => n.method == "redraw")
                .SelectMany(n => n.args.Cast<object[]>()).Where(e => (string)e[0] == "grid_line").ToList();
            // A grid_line cell is [text, hl_id, repeat?] — nvim collapses a run of identical
            // cells (e.g. the double "l" in "hello") into one cell with a repeat count, so the
            // count has to be expanded or the redrawn text comes out short.
            string text = string.Concat(lines.SelectMany(e => e.Skip(1).Cast<object[]>())
                .SelectMany(call => ((object[])call[3]).Cast<object[]>())
                .SelectMany(cell => Enumerable.Repeat((string)cell[0], cell.Length > 2 ? (int)(long)cell[2] : 1)));
            StringAssert.Contains("hello", text);
        }

        [Test] public void DisposeEndsTheReaderAndFaultsPendingRequests()
        {
            using var nvim = NvimHarness.Start();
            var client = NvimClient.Connect(nvim.Socket);
            client.Dispose();
            Assert.IsFalse(client.IsConnected);
            var ex = Assert.Throws<System.AggregateException>(() => client.Request("nvim_get_api_info").Wait(2000));
            Assert.IsInstanceOf<System.ObjectDisposedException>(ex.InnerException);
        }

        [Test] public void ConnectingToNothingFailsFast()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Assert.Throws<System.Net.Sockets.SocketException>(() => NvimClient.Connect("/tmp/mortise-no-such.sock"));
            Assert.Less(sw.ElapsedMilliseconds, 1500);
        }
    }
}
#endif
