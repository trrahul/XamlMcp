// Test scaffold for ValueCodecTests.Encode_Custom_IBinding_Implementor_Should_Return_Binding_Kind
// (M4 review-fix, nit): a standalone file (not a file-scoped namespace, so it can declare its own
// top-level `namespace Avalonia.Data`) purely so this interface's and implementor's Type.FullName
// is exactly "Avalonia.Data.IBinding" / "...FakeIBindingImplementor" - the same string
// ValueCodec.IsBindingBase checks for by name to classify an 11.x-only custom IBinding implementor
// (one that implements the marker interface directly rather than deriving from BindingBase).
//
// This never compiles against Avalonia's own (11.x-only; removed entirely on the 12.x line - see
// the comment on ValueCodec.IsBindingBase) Avalonia.Data.IBinding - it IS its own distinct type
// that happens to share that namespace+name. Probed against the real 11.3.18 package: the compiler
// resolves the unqualified "IBinding" reference below to this source-local declaration (a CS0436
// "conflicts with the imported type" warning, silenced - it explicitly confirms the local
// declaration wins), never to Avalonia.Base's, so this builds clean on both matrix legs.
#pragma warning disable CS0436 // intentional: shadows Avalonia.Base's IBinding on the 11.x leg only
namespace Avalonia.Data
{
    public interface IBinding
    {
    }

    public sealed class FakeIBindingImplementor : IBinding
    {
    }
}
#pragma warning restore CS0436
