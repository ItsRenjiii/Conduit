# Security Policy

## Supported Versions

Security fixes are released on the latest minor version of Conduit via GitHub Releases and the [ItsRenjiLabs VPM listing](https://itsrenjilabs.github.io/vpm/).

| Version | Supported |
| ------- | --------- |
| `1.1.x` | Yes |
| `< 1.1` | No — please update via VCC / ALCOM |

## Security Model

Conduit binds exclusively to local loopback (`127.0.0.1`) inside the Unity Editor, authenticates each connected AI client with a persisted per-client bearer token, restricts file and asset mutations to writable project boundaries (`Assets/` and project-local embedded packages), and maintains a versioned `.conduit/history` store for source edits.

## Reporting a Vulnerability

If you discover a security vulnerability (such as authentication bypass, loopback exposure, path traversal outside writable project roots, or unsafe harness hook/plugin behavior), please **do not** open a public GitHub issue.

Instead, report it privately using [GitHub Security Advisories](https://github.com/ItsRenjiii/conduit-unity-mcp/security/advisories/new) with reproduction steps and affected versions. We will acknowledge receipt and coordinate a fix before public disclosure.
