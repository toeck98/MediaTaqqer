using MediaTaqqer.Services;
using Xunit;

namespace MediaTaqqer.Tests;

public class GoProRenameServiceTests
{
    private readonly GoProRenameService _service = new();

    [Fact]
    public void PlanGoProRename_EmptyFolder_ReturnsEmptyList()
    {
        var result = _service.PlanGoProRename(@"C:\NonExistentFolder12345", "Test");
        Assert.Empty(result);
    }
}
