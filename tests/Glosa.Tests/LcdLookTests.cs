using Glosa.App.Controls;
using Glosa.App.Services;

namespace Glosa.Tests;

[Collection(Name)]
public class LcdLookTests : ConfigFolder
{
    [Fact]
    public void TheDisplayIsStandardUntilChosenOtherwiseAndTheChoiceIsKept()
    {
        Assert.Equal(LcdLook.Standard, new AppSettings().LcdLook);

        new AppSettings { LcdLook = LcdLook.Green }.Save();

        Assert.Equal(LcdLook.Green, AppSettings.Load(out string? problem).LcdLook);
        Assert.Null(problem);
    }
}
