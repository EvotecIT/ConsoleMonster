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
            if (raw == null) { return inputData; }
            if (!(raw is IEnumerable samples) || raw is string) { return IsMissing(raw) ? double.NaN : inputData; }
            var values = new List<object?>();
            foreach (object? sample in samples) { values.Add(IsMissing(PSText.Unwrap(sample)) ? double.NaN : sample); }
            return values.ToArray();
        }

        private static bool IsMissing(object? value) => value == null || value is DBNull || value is string text && string.IsNullOrWhiteSpace(text);
    }
}
