#if NETSTANDARD2_0 || NET472
namespace System.Diagnostics.CodeAnalysis {
    // The trimmer reads these only from the .NET 10 build; the others compile the same source.
    internal enum DynamicallyAccessedMemberTypes { PublicProperties = 0x0200 }

    [AttributeUsage(AttributeTargets.GenericParameter, Inherited = false)]
    internal sealed class DynamicallyAccessedMembersAttribute : Attribute {
        public DynamicallyAccessedMembersAttribute(DynamicallyAccessedMemberTypes memberTypes) { MemberTypes = memberTypes; }

        public DynamicallyAccessedMemberTypes MemberTypes { get; }
    }
}
#endif
