using System;
using System.Management.Automation;

namespace ConsoleMonster.PowerShell {
    /// <summary>Ends the calling script the way a <c>throw</c> statement does.</summary>
    internal static class PSScriptStop {
        /// <summary>
        /// Throws an error that a <c>catch</c> block can handle and that stops the script when nothing does.
        /// <see cref="Cmdlet.ThrowTerminatingError"/> ends only the current statement, so the next line would still run.
        /// </summary>
        /// <param name="cmdlet">The failing cmdlet, named in the error id as PowerShell does for its own errors.</param>
        /// <param name="error">The exception a <c>catch</c> block sees.</param>
        /// <param name="id">The error id.</param>
        /// <param name="category">The error category.</param>
        /// <param name="target">What failed.</param>
        internal static void Throw(Cmdlet cmdlet, Exception error, string id, ErrorCategory category, object? target) {
            var record = new ErrorRecord(error, id + "," + cmdlet.GetType().FullName, category, target);
            throw new RuntimeException(record.Exception.Message, record.Exception, record) { WasThrownFromThrowStatement = true };
        }
    }
}
