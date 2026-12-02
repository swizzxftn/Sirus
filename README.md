# SIRIUS

\<p align="center">   \<strong>Your downloads. Your universe.\</strong>   \<br/>   A native Windows BitTorrent application. \</p>

\<p align="center">   \<img src="[https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square](https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square)" alt=".NET 8"/>   \<img src="[https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D4?style=flat-square](https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D4?style=flat-square)" alt="Windows"/>   \<img src="[https://img.shields.io/badge/Architecture-x64-lightgrey?style=flat-square](https://img.shields.io/badge/Architecture-x64-lightgrey?style=flat-square)" alt="x64"/>   \<img src="[https://img.shields.io/badge/Framework-WPF-blue?style=flat-square](https://img.shields.io/badge/Framework-WPF-blue?style=flat-square)" alt="WPF"/> \</p>

---

## Overview

SIRIUS is a native Windows desktop application built around the BitTorrent protocol.

Developed with C#, WPF, XAML and .NET 8, SIRIUS integrates the MonoTorrent engine directly into the application process, providing native torrent management without relying on third-party BitTorrent clients.

The application combines a custom desktop interface, an integrated download engine and a modular architecture designed for maintainability and future development.

SIRIUS is a standalone Windows application, not a web interface wrapped in a desktop shell.

## Features

- Native Windows desktop application.
- Integrated BitTorrent engine powered by MonoTorrent.
- Torrent download management.
- Custom dark user interface.
- Procedurally generated 3D emblem.
- Local application data persistence.
- SIRIUS Free download speed limitation (60%).
- Dedicated download and library interfaces.
- Automated testing infrastructure.
- Self-contained Windows x64 publishing.

## Technology Stack

| Technology     | Purpose                      |
| -------------- | ---------------------------- |
| C#             | Primary programming language |
| .NET 8         | Application framework        |
| WPF            | Native desktop interface     |
| XAML           | Interface definition         |
| MVVM           | Application architecture     |
| MonoTorrent    | BitTorrent engine            |
| xUnit          | Automated testing            |
| GitHub Actions | Continuous integration       |

## System Requirements

### Minimum Requirements

| Component        | Requirement                                               |
| ---------------- | --------------------------------------------------------- |
| Operating System | Windows 10 version 1809 or later                          |
| Architecture     | 64-bit (x64)                                              |
| Processor        | x64-compatible processor                                  |
| Memory           | Not officially specified                                  |
| Storage          | Sufficient space for the application and downloaded files |
| Display          | Windows-compatible display                                |
| Network          | Internet connection for torrent transfers                 |

### Recommended Environment

| Component        | Recommendation                  |
| ---------------- | ------------------------------- |
| Operating System | Windows 11 64-bit               |
| Processor        | Modern multi-core x64 processor |
| Memory           | 8 GB RAM or more                |
| Storage          | SSD with sufficient free space  |
| Network          | Stable broadband connection     |
| Display          | 1920 × 1080 resolution          |

*Recommended hardware specifications are general usage recommendations, not officially validated minimum requirements.*

### Software Requirements

| Software      | Requirement                                           |
| ------------- | ----------------------------------------------------- |
| .NET SDK      | 8.0 or later (for development)                        |
| .NET Runtime  | Not required for the self-contained published version |
| Visual Studio | Optional                                              |
| Git           | Required to clone the repository                      |

**Important:** The published SIRIUS executable is self-contained. It includes the required .NET runtime, WPF dependencies and application components. No separate BitTorrent client is required.

## Installation

### Download the Latest Release

1. Visit the [SIRIUS Releases](https://github.com/swizzxftn/SiriuS/releases) page.
2. Download the latest Windows x64 release.
3. Extract the archive if necessary.
4. Launch `Sirius.exe`.

No additional .NET installation is required when using the self-contained release.

## Build from Source

### 1. Clone the Repository

```bash
git clone https://github.com/swizzxftn/SiriuS.git
```

### 2. Navigate to the Project

```bash
cd SiriuS/SIRIUS
```

### 3. Verify the .NET SDK

```bash
dotnet --version
```

Make sure that .NET SDK 8.0 or later is installed.

### 4. Restore Dependencies

```bash
dotnet restore SIRIUS.sln
```

### 5. Build the Application

```bash
dotnet build SIRIUS.sln --configuration Release
```

### 6. Run the Application

Run the WPF application project:

```bash
dotnet run --project src/Sirius.App/Sirius.App.csproj --configuration Release
```

## Publishing

To generate a standalone Windows x64 executable:

```bash
dotnet publish src/Sirius.App/Sirius.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

The published application will be generated in the project's publish output directory.

## Download Engine

SIRIUS integrates MonoTorrent directly into the application.

The integrated engine handles BitTorrent transfers without requiring external software.

The SIRIUS Free edition applies a download speed limitation equivalent to 60% of the unrestricted speed.

## Data Storage

Application data is stored locally in the Windows AppData directory.

This allows relevant application settings and user data to persist between sessions.

## Testing

SIRIUS includes an automated testing project using xUnit.

Run the complete test suite:

```bash
dotnet test SIRIUS.sln --configuration Release
```

## Continuous Integration

The repository includes GitHub Actions workflows for automated development tasks, including build and test operations.

## Project Status

SIRIUS is actively developed. Features, architecture and implementation details may evolve over time.

For updates, follow the repository and its release history.

## Contributing

Contributions and technical feedback are welcome.

1. Fork the repository.
2. Create a dedicated branch.
3. Implement your changes.
4. Test your modifications.
5. Submit a pull request with a clear description.

For bug reports and feature requests, use [GitHub Issues](https://github.com/swizzxftn/SiriuS/issues).

## License

Please refer to the repository for licensing information.

## Author

**swizzxftn**

[GitHub Profile](https://github.com/swizzxftn)

---

<img width="977" height="617" alt="image" src="https://github.com/user-attachments/assets/dc9a45d6-3e02-4e4e-8ab9-1a1dde253663" />


\<p align="center">
&#x20; \<strong>SIRIUS\</strong>
&#x20; \<br/>
&#x20; \<sub>Your downloads. Your universe.\</sub>
\</p>
