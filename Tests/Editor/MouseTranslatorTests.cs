using NUnit.Framework;
using PatrionDigital.Mortise.Editor;
using UnityEngine;

namespace PatrionDigital.Mortise.Tests
{
    public class MouseTranslatorTests
    {
        [Test] public void CellFromPositionIsClampedToTheGrid()
        {
            var rect = new Rect(10, 20, 800, 400);
            var cell = new Vector2(8, 16);
            Assert.AreEqual((0, 0), MouseTranslator.Cell(new Vector2(10, 20), rect, cell, 100, 25));
            Assert.AreEqual((1, 2), MouseTranslator.Cell(new Vector2(10 + 8 * 2 + 3, 20 + 16 + 1), rect, cell, 100, 25));
            Assert.AreEqual((24, 99), MouseTranslator.Cell(new Vector2(5000, 5000), rect, cell, 100, 25));
            Assert.AreEqual((0, 0), MouseTranslator.Cell(new Vector2(-5, -5), rect, cell, 100, 25));
        }

        [Test] public void ButtonsAndModifiers()
        {
            Assert.AreEqual("left", MouseTranslator.Button(0));
            Assert.AreEqual("right", MouseTranslator.Button(1));
            Assert.AreEqual("middle", MouseTranslator.Button(2));
            Assert.AreEqual("", MouseTranslator.Modifiers(false, false, false));
            Assert.AreEqual("S-C", MouseTranslator.Modifiers(true, true, false));
            Assert.AreEqual("A", MouseTranslator.Modifiers(false, false, true));
        }
    }
}
