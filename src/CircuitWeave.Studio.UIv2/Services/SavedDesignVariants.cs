using CircuitWeave.Studio.Integration;

namespace CircuitWeave.Studio.UIv2.Services;

internal sealed record StudioSavedScheduledVariant(
    string PublicationPath, StudioCompiledDesign Design, bool IsCurrent);

internal sealed record StudioSavedRamVariant(string? RecordPath, StudioCompiledDesign Design);
