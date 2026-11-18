namespace CircuitWeave.Studio.UIv2.Navigation;

/// <summary>Navigation taxonomy, never a compiler execution request.</summary>
public enum StageId
{
    Sources = 1,
    Bindings = 2,
    Hwir = 3,
    Optimization = 4,
    Rtl = 5,
    Simulation = 6,
    Verification = 7,
    Physical = 8
}

public enum WorkbenchView
{
    Overview,
    Sources,
    Bindings,
    Hwir,
    Optimization,
    Rtl,
    Simulation,
    Verification,
    Physical,
    Tools,
    Diagnostics,
    ImportTemplate,
    Comparison,
    Settings
}

