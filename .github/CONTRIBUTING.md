# Contributing to Conduit

Small, focused pull requests are welcome. To report a bug, suggest a new Unity/VRChat bridge verb, or propose anything larger, please open an issue on [GitHub Issues](https://github.com/ItsRenjiii/conduit-unity-mcp/issues) first so we can agree on it before you spend time on it.

## Pull Requests

**Good first changes:** typos and unclear wording, a wrong or missing fact in a document, a bug fix with clear steps to reproduce it, or an extra test.

**Please open an issue first for:** new verbs, changes to how agents are instructed, large rewrites, or anything that shortens the documents. Much of their detail is there because a shorter version failed in practice.

To keep a change safe to merge:

1. Keep it to one thing, and say what you changed and how you checked it.
2. If it touches `Docs/`, `Editor/ConduitSkills.cs`, `Harness/` or the inspector example, run `python .github/scripts/verify_skills.py`. It needs Python 3 and Node.js. GitHub runs the full check on the pull request.
3. If it touches C# code, say which Unity version you compiled it in.

**You keep the credit for your work.** A change that is used is merged from your pull request, so your commits stay under your name. If it has to be reworked first, you are credited as co-author on the commit. Your code will not be copied in and the pull request closed without credit. If a change is not a fit, you will be told why.

By opening a pull request you agree that your contribution is released under the licence of the files it changes: [GPL-3.0](../LICENSE.md), or the reuse licence in the file header for the example scripts.

## Reporting a Bug

Please include:

1. **Conduit version** (shown in `ItsRenji > Conduit` or `Packages/com.itsrenji.conduit/package.json`).
2. **Environment:** Unity version (e.g., `2022.3.22f1`, `6000.0.67f1`), VRChat SDK type and version (Worlds, Avatars, or plain Unity), and AI client (Claude, Cursor, Antigravity, Codex, OpenCode).
3. **Exact reproduction:** The verb name, arguments, target object/asset, and the exact response or Unity Console error.

## Feature Requests

Describe the Unity or VRChat workflow you are trying to automate, why existing verbs do not cover it, and what read-back evidence the new verb should return.

## Security Issues

Do not open public issues for security vulnerabilities. See [SECURITY.md](SECURITY.md).
