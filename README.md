# XmlToCsharp

Small .NET command-line tool that observes one or more XML documents and emits C# classes decorated for `XmlSerializer`.

## Requirements

- .NET 10 SDK

## Setup

```powershell
dotnet tool restore
dotnet restore
```

## Build

```powershell
dotnet build
```

## Test

```powershell
dotnet test
```

## Format

```powershell
dotnet csharpier format .
```

## Usage

```powershell
dotnet run --project src/XmlToCsharp -- sample.xml -o Generated.cs -n Generated.Xml
```

Arguments:

- XML paths: one or more input files.
- `-o`: output C# file. Defaults to `Generated.cs`.
- `-n`: generated namespace. Defaults to `Generated.Xml`.

## Repository Layout

- `src/`: application source.
- `tests/`: xUnit v3 test projects.
- `docs/`: additional documentation.
