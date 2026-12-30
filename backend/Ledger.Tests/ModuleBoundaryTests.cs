namespace Ledger.Tests;

public class ModuleBoundaryTests
{
    [Fact]
    public void Module_exposes_nothing_but_its_entry_point()
    {
        Assert.Equal([typeof(LedgerModule)], typeof(LedgerModule).Assembly.GetExportedTypes());
    }
}
