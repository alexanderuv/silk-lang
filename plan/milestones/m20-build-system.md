# Milestone 20: Build System Integration

**Duration**: Weeks 39-40
**Status**: Not Started
**Dependencies**: M19 (LSP)

## Objectives

1. Create MSBuild integration
2. Define project file format (.silkproj)
3. Enable `dotnet` CLI commands
4. Support NuGet package creation

## Tasks

### Week 39: MSBuild Integration

- [ ] Create Silk SDK
  - [ ] `Silk.Sdk` NuGet package
  - [ ] SDK props/targets
  - [ ] Import standard targets
  - [ ] Define build items

- [ ] Implement MSBuild task
  - [ ] `SilkCompile` task
  - [ ] Input: source files
  - [ ] Output: assembly
  - [ ] Incremental build support

- [ ] Define .silkproj format
  - [ ] SDK-style project
  - [ ] Property groups
  - [ ] Item groups
  - [ ] Package references

- [ ] Standard build targets
  - [ ] `Build` - compile
  - [ ] `Clean` - remove outputs
  - [ ] `Rebuild` - clean + build
  - [ ] `Pack` - create NuGet

- [ ] Integrate with dotnet CLI
  - [ ] `dotnet build`
  - [ ] `dotnet run`
  - [ ] `dotnet clean`
  - [ ] `dotnet publish`

### Week 40: Templates & Tooling

- [ ] Create project templates
  - [ ] Console application
  - [ ] Class library
  - [ ] Web API (ASP.NET Core)
  - [ ] Install via `dotnet new`

- [ ] `dotnet new silk` template
  - [ ] Template manifest
  - [ ] Default project structure
  - [ ] Sample code

- [ ] NuGet package creation
  - [ ] `dotnet pack` support
  - [ ] Package metadata
  - [ ] Include source assemblies
  - [ ] Symbols package

- [ ] Multi-project solutions
  - [ ] Project references
  - [ ] Dependency ordering
  - [ ] Parallel build

- [ ] Debug symbol generation
  - [ ] PDB files
  - [ ] Source mapping
  - [ ] Step debugging support

- [ ] Documentation
  - [ ] Getting started guide
  - [ ] Project file reference
  - [ ] CLI command reference

## Project File Format

```xml
<!-- MyApp.silkproj -->
<Project Sdk="Silk.Sdk/1.0.0">

  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Newtonsoft.Json" Version="13.0.1" />
    <PackageReference Include="Microsoft.Extensions.Logging" Version="8.0.0" />
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="../MyLib/MyLib.silkproj" />
  </ItemGroup>

</Project>
```

### Class Library
```xml
<Project Sdk="Silk.Sdk/1.0.0">

  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <GenerateDocumentationFile>true</GenerateDocumentationFile>
  </PropertyGroup>

  <PropertyGroup>
    <PackageId>MyCompany.MyLib</PackageId>
    <Version>1.0.0</Version>
    <Authors>My Company</Authors>
    <Description>A useful library</Description>
  </PropertyGroup>

</Project>
```

## SDK Structure

```
Silk.Sdk/
├── Sdk/
│   ├── Sdk.props
│   └── Sdk.targets
├── build/
│   ├── Silk.Sdk.props
│   └── Silk.Sdk.targets
├── tasks/
│   └── Silk.Build.Tasks.dll
└── tools/
    └── silkc.dll
```

### Sdk.props
```xml
<Project>
  <PropertyGroup>
    <SilkVersion>1.0.0</SilkVersion>
    <DefaultLanguageSourceExtension>.silk</DefaultLanguageSourceExtension>
  </PropertyGroup>

  <ItemGroup>
    <Compile Include="**/*.silk" Exclude="bin/**;obj/**" />
  </ItemGroup>
</Project>
```

### Sdk.targets
```xml
<Project>
  <UsingTask TaskName="SilkCompile"
             AssemblyFile="$(MSBuildThisFileDirectory)../tasks/Silk.Build.Tasks.dll" />

  <Target Name="CoreCompile" DependsOnTargets="$(CoreCompileDependsOn)">
    <SilkCompile
        Sources="@(Compile)"
        References="@(ReferencePath)"
        OutputAssembly="$(IntermediateOutputPath)$(AssemblyName).dll"
        OutputPdb="$(IntermediateOutputPath)$(AssemblyName).pdb"
        TargetFramework="$(TargetFramework)"
        Optimize="$(Optimize)"
        DebugType="$(DebugType)">
      <Output TaskParameter="OutputAssembly" ItemName="IntermediateAssembly" />
    </SilkCompile>
  </Target>
</Project>
```

## CLI Commands

```bash
# Create new project
dotnet new silk-console -n MyApp
dotnet new silk-lib -n MyLib
dotnet new silk-webapi -n MyApi

# Build
cd MyApp
dotnet build
dotnet build -c Release

# Run
dotnet run
dotnet run -- arg1 arg2

# Clean
dotnet clean

# Publish
dotnet publish -c Release -o ./publish

# Create NuGet package
dotnet pack -c Release

# Add reference
dotnet add package Newtonsoft.Json
dotnet add reference ../MyLib/MyLib.silkproj

# Restore
dotnet restore
```

## Template Manifest

```json
// .template.config/template.json
{
  "$schema": "http://json.schemastore.org/template",
  "author": "Silk Language Team",
  "classifications": ["Console", "Silk"],
  "identity": "Silk.Console",
  "name": "Silk Console Application",
  "shortName": "silk-console",
  "tags": {
    "language": "Silk",
    "type": "project"
  },
  "sourceName": "SilkConsole",
  "preferNameDirectory": true,
  "symbols": {
    "Framework": {
      "type": "parameter",
      "description": "Target framework",
      "datatype": "choice",
      "choices": [
        { "choice": "net8.0", "description": ".NET 8.0" },
        { "choice": "net9.0", "description": ".NET 9.0" }
      ],
      "defaultValue": "net8.0"
    }
  }
}
```

### Console Template
```
templates/silk-console/
├── .template.config/
│   └── template.json
├── SilkConsole.silkproj
└── src/
    └── main.silk
```

**main.silk:**
```kotlin
fun main(args: Array<String>) {
    println("Hello, Silk!")
}
```

## Debugging Support

### PDB Generation
- Emit portable PDB
- Source file mapping
- Local variable names
- Sequence points for stepping

### Launch Configuration (VS Code)
```json
{
  "version": "0.2.0",
  "configurations": [
    {
      "name": "Launch Silk App",
      "type": "coreclr",
      "request": "launch",
      "program": "${workspaceFolder}/bin/Debug/net8.0/MyApp.dll",
      "args": [],
      "cwd": "${workspaceFolder}",
      "console": "integratedTerminal"
    }
  ]
}
```

## Acceptance Criteria

- [ ] `dotnet new silk-console` creates project
- [ ] `dotnet build` compiles Silk code
- [ ] `dotnet run` executes application
- [ ] `dotnet pack` creates NuGet package
- [ ] Package references work
- [ ] Project references work
- [ ] Multi-project solutions build
- [ ] Debugging works in VS Code

## Test Plan

```csharp
[Fact]
public void MSBuild_CompilesProject()
{
    var projectDir = CreateTestProject(@"
        <Project Sdk=""Silk.Sdk/1.0.0"">
          <PropertyGroup>
            <OutputType>Exe</OutputType>
            <TargetFramework>net8.0</TargetFramework>
          </PropertyGroup>
        </Project>
    ", "fun main() { println(\"Hello\") }");

    var result = DotNet("build", projectDir);

    Assert.Equal(0, result.ExitCode);
    Assert.True(File.Exists(Path.Combine(projectDir, "bin/Debug/net8.0/Test.dll")));
}

[Fact]
public void MSBuild_RunsApplication()
{
    var projectDir = CreateTestProject(...);

    var result = DotNet("run", projectDir);

    Assert.Equal(0, result.ExitCode);
    Assert.Contains("Hello", result.Output);
}

[Fact]
public void MSBuild_PackCreatesNuGet()
{
    var projectDir = CreateLibraryProject();

    var result = DotNet("pack -c Release", projectDir);

    Assert.Equal(0, result.ExitCode);
    Assert.True(File.Exists(Path.Combine(projectDir, "bin/Release/Test.1.0.0.nupkg")));
}

[Fact]
public void Template_CreatesValidProject()
{
    var tempDir = CreateTempDirectory();

    DotNet($"new silk-console -n TestApp -o {tempDir}");
    var result = DotNet("build", tempDir);

    Assert.Equal(0, result.ExitCode);
}
```

## Deliverables

1. Silk.Sdk NuGet package
2. MSBuild task (SilkCompile)
3. .silkproj file support
4. dotnet CLI integration
5. Project templates (console, library, webapi)
6. NuGet package creation
7. Debug symbol generation
8. Documentation

## Notes

- SDK follows .NET SDK conventions
- Incremental build via input/output tracking
- Consider source generators for advanced scenarios
- Templates installed globally or via NuGet
- PDB format must match .NET debugging tools

## Post-Milestone

After M20, Silk has a complete 1.0 feature set:
- Full language implementation
- IDE support via LSP
- Integration with .NET ecosystem
- Production-ready tooling

Future work:
- Performance optimization
- REPL
- Incremental compilation
- Additional IDE plugins
