using System;

namespace ConsoleMonster.PowerShell.Display;

/// <summary>What a numeric member measures, so a generic view can show it as a size or a duration.</summary>
public enum DefaultDisplayUnit {
    /// <summary>A plain number (the default).</summary>
    None,
    /// <summary>A size in bytes, shown as KB, MB or GB.</summary>
    Bytes,
    /// <summary>A size in kilobytes (1,024 bytes), shown as KB, MB or GB.</summary>
    Kilobytes,
    /// <summary>A size in megabytes (1,024 kilobytes), shown as MB, GB or TB.</summary>
    Megabytes,
    /// <summary>A duration in milliseconds.</summary>
    Milliseconds,
    /// <summary>A duration in seconds.</summary>
    Seconds
}

/// <summary>
/// Declares what a numeric property or field measures for a generic default view. A product type can carry it; a module
/// can declare the same through <see cref="DefaultDisplayGenericView.Units"/> without changing its types. An attribute of
/// the product's own named <c>DisplayUnitAttribute</c> whose first constructor argument is a unit name is honoured too.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, AllowMultiple = false, Inherited = true)]
public sealed class DefaultDisplayUnitAttribute : Attribute {
    /// <summary>Declares the member's unit.</summary>
    /// <param name="unit">The unit.</param>
    public DefaultDisplayUnitAttribute(DefaultDisplayUnit unit) { Unit = unit; }
    /// <summary>The member's unit.</summary>
    public DefaultDisplayUnit Unit { get; }
}
