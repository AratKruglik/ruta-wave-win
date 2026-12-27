# RutaWave for Windows — documents

RutaWave for Windows is a port of
[RutaWave for macOS](https://github.com/AratKruglik/ruta-wave), a native
YouTube Music client. These documents plan the port.

| Document | Answers |
|---|---|
| [00. Product requirements](00-prd.md) | What the Windows version is, for whom, what "done" means for each release |
| [01. Porting map](01-porting-map.md) | For every interface decision, effect and platform service of the macOS app: what stands for it on Windows |
| [02. Roadmap and backlog](02-roadmap.md) | The stages, the rows, their order and dependencies |
| [Decision records](adr/README.md) | Why C# and WinUI 3, how playback, storage, media controls, packaging and the visual language are done |

When they disagree: the PRD wins on scope; the porting map and the decision
records win on how.

**Reference:** the macOS repository at commit
`d267d5cfb6a0cdecd87904efbd2851ae6d127832` (2026-12-26, version 1.0.0). Its
documents explain the product reasoning that this folder does not repeat:
[PRD](https://github.com/AratKruglik/ruta-wave/blob/d267d5c/docs/00-prd.md),
[reverse engineering of the API](https://github.com/AratKruglik/ruta-wave/blob/d267d5c/docs/01-reverse-engineering.md),
[architecture](https://github.com/AratKruglik/ruta-wave/blob/d267d5c/docs/02-architecture.md),
[risks and scope](https://github.com/AratKruglik/ruta-wave/blob/d267d5c/docs/05-risks-and-scope.md).
Its design book and UI spec (`docs/07`, `docs/08`) are **older than its
code**; for the interface, the Swift code and [01](01-porting-map.md) are the
specification.

---

## Working on an issue

Every backlog row is a GitHub issue written to be carried out by an AI coding
agent or a person, in one pull request. An issue has the same parts in the
same order:

| Part | What it gives you |
|---|---|
| **Goal** | The outcome in one or two sentences |
| **Source to port** | The macOS files that are the specification, with what to take from each |
| **Scope** | A checklist; every box is part of the row |
| **Windows notes** | APIs to use, traps, what differs from macOS |
| **Out of scope** | What belongs to another row |
| **Done when** | The acceptance checks |
| **How to verify** | Which checks an agent can run itself and which need a person on Windows |
| **Dependencies** | Rows that must be merged first, rows this one unblocks |

### 1. Get the macOS source next to this repository

```bash
git clone https://github.com/AratKruglik/ruta-wave.git ../ruta-wave-mac
```

```bash
git -C ../ruta-wave-mac checkout d267d5cfb6a0cdecd87904efbd2851ae6d127832
```

Paths in issues that start with `App/`, `Packages/`, `Scripts/` or `docs/0…`
of the macOS app are relative to `../ruta-wave-mac`. That checkout is read-only
reference: nothing is built from it, and its `CLAUDE.md` describes the macOS
project, not this one.

### 2. Follow the porting rules

They are in [ADR 0003](adr/0003-solution-structure-and-porting-rules.md) §4.
The short form:

- port the tests together with the code, same names, same cases;
- copy fixtures byte for byte;
- keep type names; use C# idioms, not transliterated Swift;
- take behaviour from the Swift code, not from the macOS documents;
- do not improve or fix behaviour during the port — report it instead;
- everything outside `src/RutaWave.App` is plain `net10.0` and must not
  reference a Windows API.

### 3. Know what you can verify

| Marked | Means | Check |
|---|---|---|
| **any OS** | Platform-neutral code | `dotnet build` and `dotnet test` locally, on macOS too; CI repeats it on Linux and Windows |
| **Windows** | XAML, Windows adapters, anything on screen | CI builds it on Windows x64 and ARM64; a person runs the manual checks of "Done when" on a Windows machine and attaches screenshots to the pull request |
| ⛔ **decision point** | The outcome can change the plan | The pull request, or a comment on the issue, records what was tried and what was observed; the owner decides |

An agent that cannot run a check says so in the pull request, listing the
manual checks that are still owed. It never reports a Windows-only check as
passed without having run it.

### 4. Deliver

- Branch `feature/<name>` from `develop`, as named in the issue; pull request
  into `develop`.
- The pull request names the macOS commit the port was made from and lists
  any deviation from the issue, the porting map or a decision record.
- If the work shows that a document is wrong, the same pull request corrects
  the document. A changed decision is a new record in `adr/`, not an edit.
- Release notes are written for app users, not as commit titles.

### Labels

| Label | Meaning |
|---|---|
| `stage:0` … `stage:7` | The stage of [02](02-roadmap.md) |
| `area:app`, `area:domain`, `area:innertube`, `area:auth`, `area:player`, `area:ui`, `area:system`, `area:plugins`, `area:release` | The part of the code |
| `P0` / `P1` / `P2` | Needed for the first beta / for parity / after parity |
| `decision-point` | Needs a manual check on Windows or a decision by the owner |
| `tracking` | An ordered list of other issues |
