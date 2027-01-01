using System;
using System.Management.Automation;

namespace ConsoleMonster.PowerShell {
    /// <summary>Reports unsupported pipeline input once before a non-input command performs its work.</summary>
    public abstract class NoPipelineInputCmdlet : PSCmdlet {
        /// <summary>Receives unsupported pipeline input so it can be rejected without one binding error per object.</summary>
        [Parameter(ValueFromPipeline = true, DontShow = true)]
        public PSObject? PipelineInput { get; set; }

        /// <inheritdoc />
        protected sealed override void ProcessRecord() {
            if (PipelineInput != null) {
                Reject(this, PipelineInput, PipelineAdvice);
                return;
            }
            ProcessWithoutPipelineInput();
        }

        /// <summary>Performs the command's normal per-record operation.</summary>
        protected virtual void ProcessWithoutPipelineInput() { }

        /// <summary>What to do with piped objects instead.</summary>
        internal virtual string PipelineAdvice => DisplayAdvice;

        private const string DisplayAdvice = "To display them, pipe them to Show-ConsoleTable.";

        internal static void Reject(PSCmdlet cmdlet, PSObject item, string advice = DisplayAdvice) {
            string name = cmdlet.MyInvocation.MyCommand.Name;
            cmdlet.ThrowTerminatingError(new ErrorRecord(new ArgumentException(name + " does not accept pipeline objects. " + advice), "UnexpectedPipelineInput", ErrorCategory.InvalidArgument, item));
        }
    }
}
