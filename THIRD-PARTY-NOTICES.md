# Third-party notices

The [MIT licence](LICENSE) of ClippyJobs covers only its own code. Third-party parts keep their own licences.

## Included in this repository

| Part | Licence |
|---|---|
| Noto Sans fonts in `ClippyJobsApi/src/ClippyJobs.SyntheticData/Fonts/` | [SIL Open Font License 1.1](ClippyJobsApi/src/ClippyJobs.SyntheticData/Fonts/OFL.txt) |
| `frontend-design` skill in `.agents/skills/frontend-design/`, from [anthropics/skills](https://github.com/anthropics/skills) | [Apache License 2.0](.agents/skills/frontend-design/LICENSE.txt) |

## Downloaded when you build or run the system

NuGet, npm and PyPI packages and container images are not part of this repository. You get them from their publishers under their own terms. Most are open source. These have other terms:

| Part | Terms |
|---|---|
| SQL Server container image | Microsoft's licence terms, which `docker-compose.yml` accepts with `ACCEPT_EULA`. No edition is set, so the image runs the Developer edition, which is not licensed for production |
| `claude-agent-sdk` (PyPI) | MIT, but it bundles the Claude Code CLI, and its use is governed by Anthropic's [Commercial Terms of Service](https://www.anthropic.com/legal/commercial-terms) |
| `Microsoft.Data.SqlClient.SNI.runtime`, `Microsoft.Identity.Client.NativeInterop` (NuGet) | Microsoft software licence terms, included in each package |

Built container images contain these parts. Check their terms before you distribute such an image.

The rules for choosing packages are in [arc42 2.1](docs/arc42/02-architecture-constraints.md#21-technical-constraints).
