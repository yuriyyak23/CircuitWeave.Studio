using CircuitWeave.Studio.SourceExport;

internal static class WorkspaceScopeTests
{
    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "cw-scope-" + Guid.NewGuid().ToString("N"));
        string workspace = Directory.CreateDirectory(Path.Combine(root, "workspace")).FullName;
        string hardware = Directory.CreateDirectory(Path.Combine(workspace, "hardware")).FullName;
        string contracts = Directory.CreateDirectory(Path.Combine(workspace, "contracts")).FullName;
        string outside = Directory.CreateDirectory(Path.Combine(root, "outside")).FullName;
        try
        {
            string project = Path.Combine(hardware, "Hardware.csproj");
            string sibling = Path.Combine(contracts, "Contracts.csproj");
            File.WriteAllText(sibling, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
            File.WriteAllText(Path.Combine(contracts, "Helper.cs"), "namespace C; public class Helper {} ");
            File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><ProjectReference Include=\"../contracts/Contracts.csproj\" /></ItemGroup></Project>");
            File.WriteAllText(Path.Combine(hardware, "Alu.cs"), "namespace H; public class Alu { C.Helper H = new(); }");
            try { PassiveSourceExport.Scan(project); throw new Exception("Implicit sibling access was allowed."); }
            catch (WorkspaceScopeException e)
            {
                if (e.Code != "CWSE1001" || e.ReferringProject != project || e.ResolvedPath != sibling || e.ApprovedRoots.Length != 1)
                    throw new Exception("Scope diagnostic is incomplete.");
            }
            var scope = new WorkspaceScope(workspace);
            var scan = PassiveSourceExport.Scan(project, scope);
            if (scan.Types.Length != 2) throw new Exception("Approved sibling was not discovered.");
            string nested = Directory.CreateDirectory(Path.Combine(workspace, "solutions")).FullName;
            string solution = Path.Combine(nested, "Nested.slnx");
            File.WriteAllText(solution, "<Solution><Project Path=\"../hardware/Hardware.csproj\" /></Solution>");
            if (PassiveSourceExport.Scan(solution, scope).Types.Length != 2)
                throw new Exception("Nested solution did not resolve relative to the solution directory.");
            var separate = new WorkspaceScope(hardware, [contracts]);
            if (PassiveSourceExport.Scan(project, separate).Types.Length != 2)
                throw new Exception("Explicit additional root failed.");
            string foreign = Path.Combine(outside, "Foreign.csproj");
            File.WriteAllText(foreign, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
            File.WriteAllText(project, "<Project><ItemGroup><ProjectReference Include=\"../../outside/Foreign.csproj\" /></ItemGroup></Project>");
            try { PassiveSourceExport.Scan(project, scope); throw new Exception("Outside reference was allowed."); }
            catch (WorkspaceScopeException e) when (e.ResolvedPath == foreign) { }
            string link = Path.Combine(workspace, "link");
            try { Directory.CreateSymbolicLink(link, outside); }
            catch (Exception e) when (e is UnauthorizedAccessException or PlatformNotSupportedException or IOException) { return; }
            File.WriteAllText(project, "<Project><ItemGroup><ProjectReference Include=\"../link/Foreign.csproj\" /></ItemGroup></Project>");
            try { PassiveSourceExport.Scan(project, scope); throw new Exception("Symlink escape was allowed."); }
            catch (InvalidDataException) { }
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
