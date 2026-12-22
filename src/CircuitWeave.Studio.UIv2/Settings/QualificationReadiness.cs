using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.UIv2.Localization;
using CircuitWeave.Studio.UIv2.Safety;

namespace CircuitWeave.Studio.UIv2.Settings;

internal enum QualificationRunProfile { Standard, ExtendedLocal, StrictIndependent }

internal enum QualificationReadinessState { Available, Missing, Incompatible, NotChecked }

internal sealed record QualificationReadinessCheck(string Requirement, QualificationReadinessState State);

/// <summary>
/// Describes locally observable launch prerequisites only. It never probes a provider,
/// reads credentials, or grants launch authority; readiness remains incomplete until
/// a trusted host performs its cancellable live preflight.
/// </summary>
internal static class QualificationReadiness
{
    internal static IReadOnlyList<QualificationReadinessCheck> Inspect(
        UiUserPreferences settings, QualificationRunProfile profile, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(settings);
        token.ThrowIfCancellationRequested();

        string T(string en, string ru) => UiStrings.Label(en, ru, settings.Language);
        var checks = new List<QualificationReadinessCheck>(7);
        StudioCSharpHlsValidationMode? requestedMode =
            RunPolicyPresentation.ToCoordinatorMode(settings.CSharpHlsRequestedMode);
        var references = settings.QualificationTrust.References ?? new QualificationProviderReferences();
        bool compatible = !settings.UnsupportedPreferenceVersion && references.IsValid() && Enum.IsDefined(profile) &&
            requestedMode is { } explicitMode && Enum.IsDefined(explicitMode) &&
            (profile != QualificationRunProfile.StrictIndependent ||
             explicitMode is StudioCSharpHlsValidationMode.Engineering or StudioCSharpHlsValidationMode.Qualification);
        checks.Add(new(T("Run mode and evidence profile", "Режим запуска и профиль свидетельств"),
            compatible ? QualificationReadinessState.Available : QualificationReadinessState.Incompatible));

        token.ThrowIfCancellationRequested();
        StudioRunPolicyRouteStatus route = CSharpHlsRunPolicyCompatibility.AssessRoute(requestedMode);
        bool connected = requestedMode is { } mode &&
            CSharpHlsRunPolicyCompatibility.ConnectedExplicitModes.Contains(mode);
        checks.Add(new(T("Core applied-run/v2 capability", "Поддержка applied-run/v2 в Core"),
            route == StudioRunPolicyRouteStatus.InvalidRequestedMode
                ? QualificationReadinessState.Incompatible
                : connected
                    ? QualificationReadinessState.NotChecked
                    : QualificationReadinessState.Missing));

        checks.Add(new(T("Host authority and publication lease", "Полномочия Host и lease публикации"),
            QualificationReadinessState.NotChecked));
        AddReference(T("Local authority reference", "Идентификатор локальных полномочий"), references.LocalAuthority);
        checks.Add(new(T("Pinned runtime and project inventory", "Закреплённая среда и состав входов проекта"),
            QualificationReadinessState.NotChecked));

        if (profile == QualificationRunProfile.StrictIndependent)
        {
            token.ThrowIfCancellationRequested();
            checks.Add(new(T("Independent issuer and provider", "Независимый издатель и провайдер"),
                QualificationReadinessState.Missing));
            AddReference(T("Independent provider reference", "Идентификатор независимого провайдера"), references.IndependentProvider);
            AddReference(T("mTLS transport reference", "Идентификатор транспорта mTLS"), references.Transport);
            AddReference(T("Credential store reference", "Идентификатор хранилища учётных данных"), references.CredentialStore);
            AddReference(T("Trust roots reference", "Идентификатор доверенных корней"), references.TrustRoots);
            AddReference(T("Deployment manifest reference", "Идентификатор манифеста развёртывания"), references.DeploymentManifest);
            AddReference(T("Independent observer reference", "Идентификатор независимого наблюдателя"), references.Observer);
        }

        return checks.AsReadOnly();

        void AddReference(string label, string? id) => checks.Add(new(label,
            id is null ? QualificationReadinessState.Missing : QualificationReadinessState.NotChecked));
    }
}
