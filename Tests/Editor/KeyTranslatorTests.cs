using NUnit.Framework;
using PatrionDigital.Mortise.Editor;
using UnityEngine;

namespace PatrionDigital.Mortise.Tests
{
    public class KeyTranslatorTests
    {
        private static string T(KeyCode k, char c = '\0', bool shift = false, bool ctrl = false, bool alt = false, bool cmd = false) =>
            KeyTranslator.Translate(k, c, shift, ctrl, alt, cmd);

        [Test] public void PrintableCharactersPassThrough()
        {
            Assert.AreEqual("a", T(KeyCode.None, 'a'));
            Assert.AreEqual("A", T(KeyCode.None, 'A', shift: true));
            Assert.AreEqual("日", T(KeyCode.None, '日'));
            Assert.AreEqual("<lt>", T(KeyCode.None, '<'));
            Assert.AreEqual("<Space>", T(KeyCode.Space, ' '));
            Assert.AreEqual("<Bslash>", T(KeyCode.None, '\\'));
            Assert.AreEqual("<Bar>", T(KeyCode.None, '|'));
        }

        [Test] public void TheKeycodeHalfOfAPrintableKeyIsConsumedSilently()
        {
            Assert.IsNull(T(KeyCode.A, '\0'));
            Assert.IsNull(T(KeyCode.A, '\0', shift: true));
            Assert.IsNull(T(KeyCode.None, '\x01'), "control characters are not text");
        }

        [Test] public void SpecialKeys()
        {
            Assert.AreEqual("<Esc>", T(KeyCode.Escape, '\x1b'));
            Assert.AreEqual("<CR>", T(KeyCode.Return, '\n'));
            Assert.AreEqual("<CR>", T(KeyCode.KeypadEnter, '\n'));
            Assert.AreEqual("<Tab>", T(KeyCode.Tab, '\t'));
            Assert.AreEqual("<BS>", T(KeyCode.Backspace, '\b'));
            Assert.AreEqual("<Del>", T(KeyCode.Delete, '\x7f'));
            Assert.AreEqual("<Up>", T(KeyCode.UpArrow));
            Assert.AreEqual("<PageDown>", T(KeyCode.PageDown));
            Assert.AreEqual("<F5>", T(KeyCode.F5));
            Assert.AreEqual("<Home>", T(KeyCode.Home));
            Assert.AreEqual("<Insert>", T(KeyCode.Insert));
        }

        [Test] public void ModifiersOnSpecials()
        {
            Assert.AreEqual("<S-Tab>", T(KeyCode.Tab, '\t', shift: true));
            Assert.AreEqual("<C-Left>", T(KeyCode.LeftArrow, ctrl: true));
            Assert.AreEqual("<C-S-Right>", T(KeyCode.RightArrow, shift: true, ctrl: true));
            Assert.AreEqual("<M-Up>", T(KeyCode.UpArrow, alt: true));
            Assert.AreEqual("<D-CR>", T(KeyCode.Return, '\n', cmd: true));
        }

        [Test] public void ModifiersOnLetters()
        {
            Assert.AreEqual("<C-a>", T(KeyCode.A, '\0', ctrl: true));
            Assert.AreEqual("<C-A>", T(KeyCode.A, '\0', shift: true, ctrl: true));
            Assert.AreEqual("<M-x>", T(KeyCode.X, '\0', alt: true));
            Assert.AreEqual("<D-s>", T(KeyCode.S, '\0', cmd: true));
            Assert.AreEqual("<C-6>", T(KeyCode.Alpha6, '\0', ctrl: true));
            Assert.AreEqual("<C-]>", T(KeyCode.RightBracket, '\0', ctrl: true));
            Assert.AreEqual("<C-M-a>", T(KeyCode.A, '\0', ctrl: true, alt: true));
        }

        [Test] public void TheCharacterHalfUnderAltOrCtrlIsSilent()
        {
            Assert.IsNull(T(KeyCode.None, 'å', alt: true), "macOS option-key composed char");
            Assert.IsNull(T(KeyCode.None, 'a', ctrl: true));
        }

        [Test] public void BareModifierKeysAreSilent()
        {
            Assert.IsNull(T(KeyCode.LeftShift));
            Assert.IsNull(T(KeyCode.LeftCommand, cmd: true));
            Assert.IsNull(T(KeyCode.LeftControl, ctrl: true));
        }
    }
}
