using System.Reflection;
using System.Xml.Linq;

namespace MedicalDepot.Architecture.Tests;

/// <summary>The four layers: their compiled assemblies and their project files.</summary>
internal static class Layers
{
    public const string DomainName = "MedicalDepot.Domain";
    public const string ApplicationName = "MedicalDepot.Application";
    public const string InfrastructureName = "MedicalDepot.Infrastructure";
    public const string ApiName = "MedicalDepot.Api";

    public static readonly Assembly Domain = typeof(MedicalDepot.Domain.Catalog.Product).Assembly;
    public static readonly Assembly Application = typeof(MedicalDepot.Application.DependencyInjection).Assembly;
    public static readonly Assembly Infrastructure = typeof(MedicalDepot.Infrastructure.DependencyInjection).Assembly;
    public static readonly Assembly Api = typeof(MedicalDepot.Api.Endpoints.AuthEndpoints).Assembly;

    /// <summary>The names of the assemblies <paramref name="assembly"/>'s compiled code refers to.</summary>
    public static string[] ReferencedAssemblies(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name!).OrderBy(n => n).ToArray();

    /// <summary>The project file of a layer, found from the backend folder that holds MedicalDepot.slnx.</summary>
    public static XDocument ProjectFile(string projectName)
    {
        var path = Path.Combine(BackendDirectory(), "src", projectName, projectName + ".csproj");
        return XDocument.Load(path);
    }

    /// <summary>The project names a project file references (e.g. MedicalDepot.Domain).</summary>
    public static string[] ProjectReferences(string projectName) =>
        ProjectFile(projectName).Descendants("ProjectReference")
            .Select(e => Path.GetFileNameWithoutExtension(e.Attribute("Include")!.Value.Replace('\\', '/')))
            .OrderBy(n => n)
            .ToArray();

    /// <summary>The package ids a project file references.</summary>
    public static string[] PackageReferences(string projectName) =>
        ProjectFile(projectName).Descendants("PackageReference")
            .Select(e => e.Attribute("Include")!.Value)
            .OrderBy(n => n)
            .ToArray();

    public static string BackendDirectory()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "MedicalDepot.slnx")))
                return dir.FullName;
        throw new InvalidOperationException("Could not find the backend folder (MedicalDepot.slnx) above " + AppContext.BaseDirectory);
    }
}
