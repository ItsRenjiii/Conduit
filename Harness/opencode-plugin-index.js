// The server part of the Conduit OpenCode plugin.
//
// OpenCode V2 resolves a configured plugin entry to a DIRECTORY and loads that directory's package; a
// configured path that is a file is skipped with "configured plugin path must be a directory". This file
// is the module OpenCode imports, and the implementation lives beside it.
export { default } from "./plugin.mjs";
