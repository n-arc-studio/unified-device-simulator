# Projects and dependencies analysis

This document provides a comprehensive overview of the projects and their dependencies in the context of upgrading to .NETCoreApp,Version=v10.0.

Detailed findings live alongside this file in `assessment/`. This page is the index: read it first, then open only the documents you need.

## Table of Contents

- [Executive Summary](#executive-summary)
  - [Highlevel Metrics](#highlevel-metrics)
  - [Projects Compatibility](#projects-compatibility)
  - [Package Compatibility](#package-compatibility)
  - [API Compatibility](#api-compatibility)
- [Top API Migration Challenges](#top-api-migration-challenges)
  - [Technologies and Features](#technologies-and-features)
  - [Most Frequent API Issues](#most-frequent-api-issues)
- [Detailed Reports](#detailed-reports)
  - [Projects Relationship Graph](assessment/project-graph.md)
  - [Aggregate NuGet packages details](assessment/nuget/aggregate-packages.md)
  - [Most Frequent API Issues (complete list)](assessment/api-issues/most-frequent-api-issues.md)
  - [Project Details](#project-details)

## Executive Summary

### Highlevel Metrics

| Metric | Count | Status |
| :--- | :---: | :--- |
| Total Projects | 11 | 0 require upgrade |
| Total NuGet Packages | 43 | All compatible |
| Total Code Files | 83 |  |
| Total Code Files with Incidents | 0 |  |
| Total Lines of Code | 19044 |  |
| Total Number of Issues | 0 |  |
| Proposed Target Framework | net10.0 |  |
| Estimated LOC to modify | 0+ | at least 0.0% of codebase |

### Projects Compatibility

| Project | Target Framework | Difficulty | Test Coverage | Package Issues | API Issues | Binding Issues | Est. LOC Impact | Description |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :--- |
| [src\UnifiedDeviceSimulator.Console\UnifiedDeviceSimulator.Console.csproj](assessment/projects/UnifiedDeviceSimulator.Console.md) | net10.0 | ✅ None | — | 0 | 0 | 0 |  | DotNetCoreApp, Sdk Style = True |
| [src\UnifiedDeviceSimulator.Core\UnifiedDeviceSimulator.Core.csproj](assessment/projects/UnifiedDeviceSimulator.Core.md) | net10.0 | ✅ None | — | 0 | 0 | 0 |  | ClassLibrary, Sdk Style = True |
| [src\UnifiedDeviceSimulator.Hosting\UnifiedDeviceSimulator.Hosting.csproj](assessment/projects/UnifiedDeviceSimulator.Hosting.md) | net10.0 | ✅ None | — | 0 | 0 | 0 |  | ClassLibrary, Sdk Style = True |
| [src\UnifiedDeviceSimulator.OpcUa\UnifiedDeviceSimulator.OpcUa.csproj](assessment/projects/UnifiedDeviceSimulator.OpcUa.md) | net10.0 | ✅ None | — | 0 | 0 | 0 |  | ClassLibrary, Sdk Style = True |
| [src\UnifiedDeviceSimulator.Protocols.Keyence\UnifiedDeviceSimulator.Protocols.Keyence.csproj](assessment/projects/UnifiedDeviceSimulator.Protocols.Keyence.md) | net10.0 | ✅ None | — | 0 | 0 | 0 |  | ClassLibrary, Sdk Style = True |
| [src\UnifiedDeviceSimulator.Protocols.Mitsubishi\UnifiedDeviceSimulator.Protocols.Mitsubishi.csproj](assessment/projects/UnifiedDeviceSimulator.Protocols.Mitsubishi.md) | net10.0 | ✅ None | — | 0 | 0 | 0 |  | ClassLibrary, Sdk Style = True |
| [src\UnifiedDeviceSimulator.Protocols.Modbus\UnifiedDeviceSimulator.Protocols.Modbus.csproj](assessment/projects/UnifiedDeviceSimulator.Protocols.Modbus.md) | net10.0 | ✅ None | — | 0 | 0 | 0 |  | ClassLibrary, Sdk Style = True |
| [src\UnifiedDeviceSimulator.Protocols.Omron\UnifiedDeviceSimulator.Protocols.Omron.csproj](assessment/projects/UnifiedDeviceSimulator.Protocols.Omron.md) | net10.0 | ✅ None | — | 0 | 0 | 0 |  | ClassLibrary, Sdk Style = True |
| [src\UnifiedDeviceSimulator.Simulators\UnifiedDeviceSimulator.Simulators.csproj](assessment/projects/UnifiedDeviceSimulator.Simulators.md) | net10.0 | ✅ None | — | 0 | 0 | 0 |  | ClassLibrary, Sdk Style = True |
| [src\UnifiedDeviceSimulator.Web\UnifiedDeviceSimulator.Web.csproj](assessment/projects/UnifiedDeviceSimulator.Web.md) | net10.0 | ✅ None | — | 0 | 0 | 0 |  | AspNetCore, Sdk Style = True |
| [tests\UnifiedDeviceSimulator.Tests\UnifiedDeviceSimulator.Tests.csproj](assessment/projects/UnifiedDeviceSimulator.Tests.md) | net10.0 | ✅ None | — | 0 | 0 | 0 |  | DotNetCoreApp, Sdk Style = True |

### Package Compatibility

| Status | Count | Percentage |
| :--- | :---: | :---: |
| ✅ Compatible | 43 | 100.0% |
| ⚠️ Incompatible | 0 | 0.0% |
| 🔄 Upgrade Recommended | 0 | 0.0% |
| ***Total NuGet Packages*** | ***43*** | ***100%*** |

### API Compatibility

| Category | Count | Impact |
| :--- | :---: | :--- |
| 🔴 Binary Incompatible | 0 | High - Require code changes |
| 🟡 Source Incompatible | 0 | Medium - Needs re-compilation and potential conflicting API error fixing |
| 🔵 Behavioral change | 0 | Low - Behavioral changes that may require testing at runtime |
| ✅ Compatible | 0 |  |
| ***Total APIs Analyzed*** | ***0*** |  |

## Top API Migration Challenges

### Technologies and Features

| Technology | Issues | Percentage | Migration Path |
| :--- | :---: | :---: | :--- |

### Most Frequent API Issues

| API | Count | Percentage | Category |
| :--- | :---: | :---: | :--- |

The table above is the top 10. See [the complete list](assessment/api-issues/most-frequent-api-issues.md) for every affected API.

## Detailed Reports

- [Projects Relationship Graph](assessment/project-graph.md)
- [Aggregate NuGet packages details](assessment/nuget/aggregate-packages.md)
- [Most Frequent API Issues (complete list)](assessment/api-issues/most-frequent-api-issues.md)

### Project Details

- [src\UnifiedDeviceSimulator.Console\UnifiedDeviceSimulator.Console.csproj](assessment/projects/UnifiedDeviceSimulator.Console.md)
- [src\UnifiedDeviceSimulator.Core\UnifiedDeviceSimulator.Core.csproj](assessment/projects/UnifiedDeviceSimulator.Core.md)
- [src\UnifiedDeviceSimulator.Hosting\UnifiedDeviceSimulator.Hosting.csproj](assessment/projects/UnifiedDeviceSimulator.Hosting.md)
- [src\UnifiedDeviceSimulator.OpcUa\UnifiedDeviceSimulator.OpcUa.csproj](assessment/projects/UnifiedDeviceSimulator.OpcUa.md)
- [src\UnifiedDeviceSimulator.Protocols.Keyence\UnifiedDeviceSimulator.Protocols.Keyence.csproj](assessment/projects/UnifiedDeviceSimulator.Protocols.Keyence.md)
- [src\UnifiedDeviceSimulator.Protocols.Mitsubishi\UnifiedDeviceSimulator.Protocols.Mitsubishi.csproj](assessment/projects/UnifiedDeviceSimulator.Protocols.Mitsubishi.md)
- [src\UnifiedDeviceSimulator.Protocols.Modbus\UnifiedDeviceSimulator.Protocols.Modbus.csproj](assessment/projects/UnifiedDeviceSimulator.Protocols.Modbus.md)
- [src\UnifiedDeviceSimulator.Protocols.Omron\UnifiedDeviceSimulator.Protocols.Omron.csproj](assessment/projects/UnifiedDeviceSimulator.Protocols.Omron.md)
- [src\UnifiedDeviceSimulator.Simulators\UnifiedDeviceSimulator.Simulators.csproj](assessment/projects/UnifiedDeviceSimulator.Simulators.md)
- [src\UnifiedDeviceSimulator.Web\UnifiedDeviceSimulator.Web.csproj](assessment/projects/UnifiedDeviceSimulator.Web.md)
- [tests\UnifiedDeviceSimulator.Tests\UnifiedDeviceSimulator.Tests.csproj](assessment/projects/UnifiedDeviceSimulator.Tests.md)


