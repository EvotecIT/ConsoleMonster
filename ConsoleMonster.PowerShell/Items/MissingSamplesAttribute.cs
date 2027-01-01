using System;
using System.Collections;
using System.Collections.Generic;
using System.Management.Automation;

namespace ConsoleMonster.PowerShell {
    /// <summary>Keeps missing samples of a number array apart from zero, which PowerShell makes of $null and empty text.</summary>
    [AttributeUsage(AttributeTargets.Property)]
    internal sealed class MissingSamplesAttribute : ArgumentTransformationAttribute {
        /// <inheritdoc />
        public override object? Transform(EngineIntrinsics engineIntrinsics, object? inputData) {
            object? raw = PSText.Unwrap(inputData);
            if (!(raw is IEnumerable samples) || raw is string) { return inputData; }
            var values = new List<object?>();
            foreach (object? sample in samples) {
                object? value = PSText.Unwrap(sample);
                values.Add(value == null || value is DBNull || value is string text && string.IsNullOrWhiteSpace(text) ? double.NaN : sample);
            }
            return values.ToArray();
        }
    }
}
