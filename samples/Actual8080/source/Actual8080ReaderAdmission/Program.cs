using CircuitWeave.Studio.Integration;
using CircuitWeave.Studio.Contracts;

if (args.Length != 2 || args[1].Length != 64 || !args[1].All(Uri.IsHexDigit))
{
    Console.Error.WriteLine("Usage: Actual8080ReaderAdmission <studio.project.json> <expected-manifest-sha256>");
    return 2;
}

string projectPath = Path.GetFullPath(args[0]);
string expectedManifestSha256 = args[1];
StudioLoadResult<StudioWorkspaceSession> result = await new StudioWorkspaceLoader()
    .OpenPinnedAsync(projectPath, expectedManifestSha256);
if (!result.Success || result.Value is null)
{
    Console.WriteLine($"reader=Refused\nproject={projectPath}\nexpectedManifestSha256={expectedManifestSha256}\nerror={result.Error ?? "no diagnostic"}\npublication=NotRun\nsemanticVerification=NotRun\nstatus=CandidateOnly");
    return 1;
}

StudioWorkspaceSession session = result.Value;
Console.WriteLine($"reader=Accepted\nproject={projectPath}\nprojectId={session.Project.ProjectId}\nprojectManifestSha256={session.ProjectManifestSha256}\nartifactCount={session.Artifacts.Count}");
foreach (StudioArtifactInspection artifact in session.Artifacts.OrderBy(item => item.Artifact.Id, StringComparer.Ordinal))
    Console.WriteLine($"artifact id={artifact.Artifact.Id} bytes={artifact.ActualSize} sha256={artifact.ActualSha256} hasDeclaredDigest={artifact.HasDeclaredDigest}");
Console.WriteLine("authority=CandidateOnly\npublication=NotRun\nsemanticVerification=NotRun\nintegrated=false");
return 0;
