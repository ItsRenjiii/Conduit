# Conduit TODO - open work

> Conduit conventions - subject file. Index: `conduit-instructions.md`.
> **Read this file before picking up work on Conduit itself, and when one of the known conditions below
> shows up while you are working.**
>
> **This file owns what is UNFINISHED, and nothing else goes in it.** The moment something is settled its
> RULE moves to the subject that owns it and the entry is deleted - never annotated as done. The reverse
> applies just as hard: a subject file may carry a two-line warning about an open condition, but the
> investigation lives here, and a subject file pointing at this one for an entry that does not exist is a
> dangling pointer. How to choose and write a fix is `conduit-bridge-authoring.md`; this file only says
> what is still wrong.

This is the backlog: open bugs in the bridge, undiagnosed conditions, unanswered questions, and wanted
verbs.

**Rules for this file.** An entry earns its place by being actionable: it says what is wrong or unknown,
what has already been observed, and what to do next. **Delete an entry the moment it lands** - do not
annotate it as done, do not keep a "previously listed and now BUILT" trophy shelf. Implement anything here
to the bar in `conduit-bridge-authoring.md`: truthful specific feedback, never report success for a no-op,
atomic validation before mutation. Edits to existing verb handlers go live immediately after compile; only
new or renamed typed wrappers require reconnecting the MCP before exercising the real path
(`conduit-bridge-authoring.md`).

**Verify an entry still reproduces before fixing it.** Entries outlive the behaviour they describe. A
clearing pass found two already fixed, one describing a whole missing verb for a gap that had since closed -
building it would have shipped a second way to do something the bridge already did - and one whose stated
cause was wrong. Reproduce first; if it does not reproduce, delete the entry and record what is actually
true instead.

**An entry must carry its exact reproduction - the call, its target, and the response verbatim.** Write a
command line a reader can paste to get a yes or no in one attempt. A stated conclusion ("X cannot reach Y")
drops the conditions that produced it, which is precisely what the rule above needs, so the entry can be
neither confirmed nor retired and survives on faith instead of evidence.

---

### Wanted: a versioned edit verb for stylesheets and documents

**Give `.uss` stylesheets and `.md` documents the same versioned exact-string edit path C# and shader sources
have, so their history lands in Conduit's own pruned store instead of the client's.** Neither the script
verbs nor the shader verbs take them, so a `.uss` or `.md` change goes through the client's native file
tools, whose checkpoint feature copies the whole file into the user's profile drive before every edit and
never prunes it.

- Observed (Claude Code): `%USERPROFILE%\.claude\file-history` held 15.66 GB, of which
  326 copies were a single ~48 MB `.unity` scene file; the rest totalled about 100 MB.
  The user keeps client cleanup disabled on purpose, so the client never reclaims it.
- Next: a sibling verb on the shared batch engine (`RunBatchEdit`) with the same rules - each file read
  first, atomic all-or-nothing, version history with pruning - and a verdict fitting each kind: a `.uss`
  import's own errors, and none for a document, which nothing compiles.

### Wanted: a scene-safe path for the text edits agents make to `.unity` files

**Find out which scene changes still send agents to the native file tools, and give each one a verb that
edits inside Unity and saves through Unity.** Every native edit of a scene copies the whole scene into the
client's checkpoint store (the 326 copies above), and a text edit of serialised YAML can also leave a scene
Unity no longer loads cleanly.

- Next: list the cases from transcripts (GUID or reference swaps, bulk renames, removing broken components,
  moving objects between scenes) and check each against the existing verbs (`assets-replace-references`,
  `rename-object`, `gameobject-remove-missing-scripts`, `gameobject-set-parent`); add a verb only for a case
  none of them covers.

### Wanted: `console-get-logs` without stack traces unless they are asked for

**Return one line per entry by default, and the full text with its stack trace only on request.** The verb
always sends every entry in full, and neither its signature nor its note says so, so an agent checking for
errors after a change pays for every trace in the buffer.

- Observed: `console-get-logs` with `{"count": 30}` after one short Play Mode check, holding almost only
  ordinary logs, returned 30,395 characters and added about 22,000 tokens to the calling session.
- Next: add an optional argument through `ConduitParam.Enum` that selects the full text, default to the
  one-line shape `summary` already prints with its entry numbers, and have the reply and the note both name
  `entry` as the way to read one in full. Keep errors from the current compile in full, since those are
  what the caller came for. `tail` and `head` send full traces too, so decide all three together.

### Wanted: EasyRoads3D verbs, as a soft dependency like ProBuilder

**Add `easyroads-*` verbs that lay roads and junctions through the EasyRoads3D v3 Pro scripting API
(`EasyRoads3Dv3.ERRoadNetwork`, `ERRoad`, `ERConnection`), compiled only when that assembly is present.** Road
networks are currently built with scratch editor code. Facts about EasyRoads itself belong to the project using it,
not to these documents. The one rule a verb must carry: check that a road's cross-section matches a crossing's before
joining them and say so, since EasyRoads refuses a mismatched join with a bare `false`.
