using MTGFabric.UI;
using NUnit.Framework;

namespace MTGFabric.Tests
{
    public class SettingsFocusTests
    {
        sealed class Node
        {
            public readonly string Name;
            public readonly Node Parent;
            public bool Available = true;

            public Node(string name, Node parent = null)
            {
                Name = name;
                Parent = parent;
            }
        }

        readonly Node list = new("Content");
        readonly Node search = new("Search settings");

        SettingsFocus Key(Node item) => item != null && item.Available
            ? SettingsFocus.Capture(list, item, n => n.Parent, n => n.Name) : default;

        [Test]
        public void RebuiltSwitchIsSelectedByIdentityNotOrder()
        {
            var old = new Node("Option Show frames per second", list);
            var key = Key(old);
            old.Available = false; // deferred destruction can leave the old row in the hierarchy
            var replacement = new Node(old.Name, list);
            Assert.AreSame(replacement, key.Resolve(new[] { old, new Node("Option Window", list), replacement }, Key, search));
        }

        [Test]
        public void AChoiceMustMatchBothItsRowAndItsButton()
        {
            Node Choice(string row, string label) => new(label, new Node("Choices", new Node(row, list)));
            var key = Key(Choice("Option Window", "Button Window"));
            var replacement = Choice("Option Window", "Button Window");
            var choices = new[]
            {
                Choice("Other row", "Button Window"), Choice("Option Window", "Button Full screen"), replacement
            };
            Assert.AreSame(replacement, key.Resolve(choices, Key, search));
        }

        [Test]
        public void AStatusRefreshKeepsCancelAndNeverSubstitutesConfirmation()
        {
            var row = new Node("Reset sound settings", list);
            var key = Key(new Node("Reset sound: Cancel", row));
            var redrawn = new Node(row.Name, list);
            var cancel = new Node("Reset sound: Cancel", redrawn);
            var confirm = new Node("Reset sound: Reset now", redrawn);
            Assert.AreSame(cancel, key.Resolve(new[] { confirm, cancel }, Key, search));
            cancel.Available = false;
            Assert.AreSame(search, key.Resolve(new[] { confirm, cancel }, Key, search));
            Assert.AreSame(search, key.Resolve(new[] { confirm }, Key, search));
        }

        [Test]
        public void RemovedDisabledOrAmbiguousChoicesFallBackToSearch()
        {
            var key = Key(new Node("Option Window", list));
            var same = new Node("Option Window", list);
            Assert.AreSame(search, key.Resolve(new Node[0], Key, search));
            Assert.AreSame(search, key.Resolve(new[] { same, new Node(same.Name, list) }, Key, search));
            same.Available = false;
            Assert.AreSame(search, key.Resolve(new[] { same }, Key, search));
        }

        [Test]
        public void NoSelectionTypingOrFocusElsewhereNeverMovesToTheListOrSearch()
        {
            var row = new Node("Option Window", list);
            var otherPage = new Node(row.Name, new Node(list.Name));
            var disabled = new Node(row.Name, list) { Available = false };
            foreach (var old in new[] { null, list, search, otherPage, disabled })
                Assert.IsNull(Key(old).Resolve(new[] { row }, Key, search));
        }
    }
}
