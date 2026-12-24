using System.Runtime.CompilerServices;
using Bunit;

namespace MediaTaqqer.Tests;

internal static class TestSetup
{
    /// <summary>Ab Werk wartet bUnit nur eine Sekunde. Auf einem ausgelasteten CI-Runner reicht das nicht immer.</summary>
    [ModuleInitializer]
    internal static void Initialize() => BunitContext.DefaultWaitTimeout = TimeSpan.FromSeconds(15);
}
