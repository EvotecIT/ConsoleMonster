using System;
using PowerForge.Fluent;

namespace ConsoleMonster.Interactive {
    /// <summary>Named, lazy object-tree construction shared by Ui.TreeSelect and PowerShell.</summary>
    [Fluent]
    public sealed class TreeSelectInputOptions : AppInputOptions {
        /// <summary>The explorer model with member adapters and expansion limits.</summary>
        public ObjectExplorer? Explorer { get; set; }
        /// <summary>Natural visible content rows.</summary>
        public int Height { get; set; } = 20;
        /// <summary>Enables the find bar on / and Ctrl+F.</summary>
        public bool Find { get; set; }
        /// <summary>The shared app-state key for the node position in the expanded subtree before filtering.</summary>
        public string? LinkKey { get; set; }
        /// <summary>Constructs a persistent tree input.</summary>
        public TreeSelect Build() {
            var control = new TreeSelect(Key, Explorer ?? throw new ArgumentException("A tree needs Explorer.")) { Height = Height, Find = Find, LinkKey = LinkKey, Label = Label ?? Explorer.Title, Disabled = Disabled, TabIndex = TabIndex, ValidationMessage = ValidationMessage };
            if (OnChange != null) { control.Changed += OnChange; }
            return control;
        }
    }
}
