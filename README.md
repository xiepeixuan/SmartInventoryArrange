# Smart Inventory Arrange

![Key numbers: 677,000+ subscribers, 5-star rating, 60+ versions, 8,205 golden test cases](docs/readme/stats.svg)

**Safety-first automatic arrangement for a live inventory system with 670,000+ subscribers.
Designed, specified and shipped by directing AI coding agents.**

Beyond the game, this project is a case study in three questions that matter for any automated system used by many people: how to define a good outcome when goals compete, how to change a live system without harming its users, and how to make AI-written software trustworthy enough to ship.

### Highlights

- **Real users at scale.** Released on 11 Oct 2026. By 11 Dec 2026: 677,000+ Steam Workshop subscribers, a 5-star Steam rating from 2,837 ratings, 15,000+ unique downloads on Nexus Mods, and 60+ public versions.
- **An optimization problem, not a script.** I framed sorting as constrained 2D irregular packing with ranked (lexicographic) objectives. The shipped solver arranges up to 189 items in a 480-cell container in 1.8–2.9 s inside the running game.
- **Transactions, not hopes.** Every layout is applied as one batch: snapshot, solve on detached data, re-check every move with the game's own rules, commit, verify, and roll back with proof if anything differs.
- **A large AI-written codebase under control.** About 24,000 lines of C# and 14,000 lines of tests, written by AI agents from my specifications and gated by 8,205 golden cases, 1,591 replays, 59 contract test suites, SHA-256-verified packages and blinded, hash-committed evaluations.
- **Measured, then fixed.** In-game timing showed the delay came from repeated reads of item state, not from the search. The fixes spread that work over frames and cut memory allocation by 28–86% in offline tests.

### At a glance

- **What it is:** a mod that replaces the built-in "Sort" button of the PC game *Probably Stolen*. It keeps items of the same kind together, aligns rows, and never risks losing an item.
- **My role:** creator and product lead (Steam: **PtitLardon**). I set the requirements, layout goals, safety rules and release decisions, and I handle player feedback.
- **How it was built:** code, tests and documentation were written by AI coding agents (Codex) under written rules and a release gate. See [My role and the use of AI](#my-role-and-the-use-of-ai).
- **Stack:** C#, Harmony, the game's native Mono mod loader, Python and PowerShell tooling, GitHub Actions.

![Same 32 items arranged by the built-in sort and by Smart Inventory Arrange](docs/readme/before-after.svg)

**Contents:** [Problem](#the-problem) · [Optimization model](#the-optimization-model) · [What makes it hard](#what-makes-it-hard) · [Decisions](#key-decisions-and-why) · [Safety](#safety-all-or-nothing) · [Trustworthy AI-written code](#making-ai-written-code-trustworthy) · [Measurement](#measure-first-then-improve) · [Design for scale](#designing-for-670000-subscribers) · [Feedback](#listening-to-players) · [Privacy](#privacy-and-ethics) · [My role](#my-role-and-the-use-of-ai) · [Limitations](#limitations-and-next-steps)

## The problem

The game's built-in sort only asks one question: *does everything fit?* Different items end up mixed together, items of one kind are spread across the container, and orientation changes from item to item. With large storage, players lose time looking for things.

This is a small version of a real operations problem: **slotting** in a warehouse, where you decide where each item goes so that people can find it quickly, while respecting capacity and fixed equipment. I borrowed ideas from slotting. This project is not a warehouse system.

| Warehouse idea | In this project |
|---|---|
| Class-based storage | Keep each kind of item in one block |
| Putaway to an assigned location | Send a new item to the tab that already holds the same kind |
| Re-slotting | "Make room": shift items so a new arrival fits |
| Fixed fixtures | "Keep in place": chosen items never move |
| Mistake-proofing (poka-yoke) | The game re-checks every move; on any refusal the whole batch rolls back |

## The optimization model

A container is a grid of cells, some of which may be unusable. Each item has an irregular shape (a cell mask) and a set of allowed orientations. The solver chooses a position and an orientation for every movable item.

**Constraints**

- Items stay inside usable cells and never overlap.
- Fixed items do not move: items the player chose to keep in place, and items the game locks.
- Every placement must be accepted by the game's own rules. Some of these rules cannot be fully modelled offline, so they are checked again on the live game at commit time (see [Safety](#safety-all-or-nothing)).

**Objectives, in ranked order** (simplified)

```math
\operatorname{lexmin}_{x}\;\bigl(\,f_{\text{split}}(x),\; f_{\text{align}}(x),\; f_{\text{order}}(x),\; f_{\text{gaps}}(x)\,\bigr)
```

1. **Split:** items of one kind should form one block.
2. **Align:** rows line up and items share one orientation.
3. **Order:** large items are placed first.
4. **Gaps:** fewer empty cells trapped between items.

How strictly each goal is weighed depends on how full the container is. The solver picks a dense, balanced or tidy mode from the occupancy, and each mode compares the goals in a different order.

**Search.** The solver, implemented by Codex, uses beam search with free-rectangle and skyline placement. It runs under a deterministic work budget instead of a wall-clock deadline, so the same input always gives the same result. It does not promise a global optimum. If it finds no valid layout, the original layout stays.

## What makes it hard

- **A closed, live system.** The game's source code is not available. Its rules were checked against the compiled code, and every move is re-validated by the game itself.
- **Real-time limits.** The work happens inside the game's frame loop. Main-thread work is spread over frames, about 1–3 ms per frame.
- **Other mods.** Other mods patch the same code paths. The mod must stay safe when they add unknown items or block moves, and must explain conflicts without blaming anyone on weak evidence.
- **A runtime migration with users on board.** The first versions ran on MelonLoader and IL2CPP. On 28 Oct 2026 the project moved to the game's native Mono mod loader, and it has shipped 50+ versions on it since.
- **Three languages, many screen sizes.** All text is checked for fit in Chinese, English and Russian, and the settings window is reviewed at 1080p, 2K and 4K.

![Architecture with a main-thread adapter and a pure-data solver](docs/readme/architecture.svg)

## Key decisions and why

| Decision | Why |
|---|---|
| **Correctness before tidiness.** If the game refuses any move, nothing changes. | Losing one item from dozens of hours of play costs far more than a less tidy layout. |
| **"A good layout" as ranked goals:** same kind together → aligned rows and one orientation → large items first → fewer gaps. Full and half-empty containers use different priorities. | This turns sorting into 2D irregular packing with ranked (lexicographic) objectives. One mixed score would hide trade-offs; a ranking makes them explicit and testable. The solver, written by Codex, compares candidate layouts in this order. |
| **Same item first when choosing a tab:** a tab named after the exact item, then a tab that already holds the same item, then a tab of a related category. | Where a player already put something is stronger evidence than a category guess. |
| **Reading time by language and length** instead of a fixed 15 seconds. | My own reading speed in Chinese is not a fair standard for English and Russian readers. |
| **Zero learning cost in the settings redesign.** All 41 settings kept. | When hundreds of thousands of people use a tool, their habits are part of the interface. |
| **New and experimental features off by default.** New defaults apply to new users only. | At this scale a default is a decision made for most users. |

## Safety: all or nothing

![Five-step safe commit with whole-batch rollback](docs/readme/safe-commit.svg)

This rule was in the project description from the early versions on Nexus Mods, and every later mechanism grew out of it. Two real cases:

- **3.17.81.** A player posted a log: crates from a brewing mod made the whole page fail to sort. Now a refused item stays where it is and the rest is still arranged. The limit of three such items per run was proposed in code review and approved by me.
- **An unknown item.** On a counter added by another mod, Smart Arrange met an item it did not understand. It stopped before moving anything, and the player's items stayed intact.

## Making AI-written code trustworthy

![Human and AI development workflow with a release gate](docs/readme/workflow.svg)

Most of the code was written by an AI agent, so every change has to be checked against evidence, not accepted on trust.

- **Written rules.** [AGENTS.md](AGENTS.md) lists red lines D06–D13. Agents may not read player saves or logs without separate permission. Nothing is published without my approval. A version number is never reused. Frozen expected results may not be edited to make a test pass.
- **Release gate.** Before each release: [208 synthetic layout replays and 8,205 golden cases](mono/frozen/) in this repository, 1,383 arrangement replays kept outside it, and [59 contract test suites](mono/tests/MonoContract/).
- **Reproducible releases.** Only the reviewed package ships; it is never rebuilt. Every file is checked by SHA-256 and recorded in an [append-only version ledger](mono/packaging/versions.json). After publishing, the package is downloaded again from an empty cache and compared. Each version has a rollback plan that is rehearsed on a copy first.
- **Prove that a check works.** Release candidate rc.5 missed a cut-off Russian notice. The fix began with a new check, shown to fail on the old build and pass on the new one.
- **Documents stay honest.** Decision records and process documents live in [docs/mono](docs/mono/), and a document may not claim more than its evidence shows.
- **Fix the cause, then prevent it.** In 3.17.67 some Chinese item names appeared in English. The cause: a background warm-up read the game's name table before the game language had loaded. After the fix, every release must pass a check that background code makes zero references to game code.
- **Blinded A/B evaluation for algorithm changes.** Both versions start from the same inventory. Results are labelled A and B at random, and the key is sealed with a published SHA-256 hash before judging. Two rounds were run. The judges were the AI reviewer and a designer proxy, not players.
- **The store page follows the same process.** The Workshop page was redesigned in three languages, rehearsed on a private copy, and published with a tested rollback. See the [Workshop page guide](docs/mono/WORKSHOP_PAGE.md).

## Measure first, then improve

| What | Result | How it was measured |
|---|---|---|
| Sorting time, 170-cell container (50–66 items) | 0.9–1.4 s | In game, 10 sorts, v3.17.22 (31 Oct 2026) |
| Sorting time, 480-cell container (123–189 items) | 1.8–2.9 s | Same session |
| Cause of the delay | Repeated reads of item state (8 per item per sort), not the search | Development records |
| Fix | Reads spread over several frames, about 1–3 ms per frame | Development records |
| Memory allocation, large gun cabinet | 90.9 → 65.1 MB (−28.5%) | Offline, game's Mono runtime, median, 3.17.68 → 3.17.69 |
| Memory allocation, 300+ cells without firearms | 16.6 → 8.3 MB (−49.9%) | Same |
| Memory allocation, "make room" | 14.5 → 2.0 MB (−86.1%) | Same |

In-game timing and offline memory tests are different measurements and are not combined into one "speed-up" number. The mod collects no data, so there are no crash-rate figures.

## Designing for 670,000+ subscribers

![Settings page before and after regrouping](docs/readme/settings.svg)

- **Settings by timing.** The 41 options are grouped by *when* they act: when you sort, when you drop an item, and in the window itself. The page went from about 1,250 px to about 600 px, so it fits common screens without scrolling. A short notice told existing users that all their settings were still there.
- **Notices people can finish.** Reading time is 8 Chinese characters per second, or 15 characters per second for English and Russian, between 12 and 60 seconds. Hovering pauses the timer, but only after real mouse movement in the last 2 seconds. A click anywhere closes the notice, and it counts as read after 5 seconds.
- **Careful defaults.** Experimental features start off. Using tab names to choose a tab is also off by default. New default values apply to new users only.
- **Three languages.** The interface follows the game language. Automated checks make sure that text in all three languages fits its box.

## Listening to players

Feedback comes through 590+ Steam comments and 21 Nexus Mods posts. Fixes usually ship within two days.

| What players reported | What changed |
|---|---|
| A player asked for a way to take back a sort | Undo |
| English speakers could not finish reading the 15-second notice | Reading time based on language and length |
| Items were still auto-sorted after a player turned off the machine bay | A separate switch for machine bays (3.17.77) |
| Update notices for people playing on phones or by streaming | Notices can be paused, and a click anywhere closes them (3.17.78) |
| A fruit was sent to the wrong tab | Same-item-first tab choice; fruit sorted by quality (3.17.79) |
| Crates from a brewing mod blocked a whole page | Refused items stay in place, the rest is arranged (3.17.81) |

"Keep in place" and sorting across tabs were my own ideas. Undo came from a player.

## Privacy and ethics

- The mod collects no player data.
- AI agents may not read saves or game logs without separate permission. Self-tests use a dedicated test save.
- Commits use a pseudonymous identity. The full history was audited for private information before the repository was made public.
- The "copy diagnostics" button leaves out raw error text that could contain local file paths.
- A conflict hint names another mod only on direct evidence: the game's own call was skipped by that mod, or the mod appears in the error stack. A patch at the same place is shown as context only, without naming its author.
- The Nexus Mods page is labelled as AI-generated.

## My role and the use of AI

| Who | Responsibilities |
|---|---|
| **Me** | Defined the problem and the layout goals. Set the safety principle and the written rules. Made the product decisions in this README, including the tab-choice order, reading-time rules, settings requirements and the default for tab names. Proposed "keep in place" and sorting across tabs. Approved or rejected proposals from review. Made every release decision. Read player feedback and tested in game. |
| **Codex (AI coding agent)** | Wrote all code (about 24,000 lines of C#), tests (about 14,000 lines) and documentation in this repository, including the solver. |
| **AI reviewer** | Checked reports against the evidence and proposed changes, such as the three-item retry limit, which I approved. |
| **Translation** | Chinese is the original. English and Russian texts were translated by AI. |

I did not write the code by hand. My work was deciding what "good" means, what must never happen, and when the evidence was strong enough to ship.

## Limitations and next steps

- **Tidier is not always denser.** In an offline comparison on one synthetic container, Smart Arrange grouped items better than the built-in sort, but it sometimes left more enclosed gaps and took longer to compute. I chose tidiness and findability. The trade-off is documented, not hidden.
- **No player study yet.** The blinded evaluations used internal judges, and their results have not been tallied. A next step is a small, consent-based test with real players.
- **Timing data is old.** The last in-game timing is from v3.17.22. Later improvements were measured offline only.
- **No usage data by design.** Without telemetry I cannot see crash rates or how often a feature is used. This is a deliberate privacy choice.
- **Machine translation.** A native-speaker review of the English and Russian text would improve quality.

## Repository map

| Path | Contents |
|---|---|
| [mono/src](mono/src/) | C# source: game adapter, safe-commit transactions and the arrangement solver |
| [mono/tests](mono/tests/) | Contract tests, replays and golden tests |
| [mono/frozen](mono/frozen/) | Frozen public golden cases and layout replays |
| [mono/tools](mono/tools/) and [mono/packaging](mono/packaging/) | Build and release guards, package manifest, version ledger |
| [docs/mono](docs/mono/) | Architecture, design decisions, release process, Workshop page guide |
| [AGENTS.md](AGENTS.md) | Written rules for AI agents |
| [CHANGELOG.txt](CHANGELOG.txt) | Release notes |

**Links:** [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3829206666) · [Nexus Mods](https://www.nexusmods.com/probablystolen/mods/691) · [License: MIT](LICENSE) (game files and assets are not included; see [license scope](LICENSE_SCOPE.md))

---

## For developers

This is a native Mono / IMod mod for *Probably Stolen*. The source version and the published version are recorded in [VERSION.json](VERSION.json); what was actually shipped is checked against the [Steam Workshop change log](https://steamcommunity.com/sharedfiles/filedetails/changelog/3829206666). [CHANGELOG.txt](CHANGELOG.txt) lists released changes. Developer documents in [docs/mono](docs/mono/) are written in Chinese.

### Using the mod

- **Arrange:** right-click a container and choose "Smart Arrange" or "Keep-in-Place Arrange", or bind shortcuts for arranging and undo. "Choose items" sets keep-in-place rules by category or by item type. A normal arrangement never moves items between tabs, and the game's own locks always apply.
- **When placing items:** making room, choosing storage tabs by contents, arranging after putting items in, and forced placement with Alt are in this group. Choosing tabs by contents is off by default. When it is on, "Use tab names" and "Sort across tabs (experimental)" become available, and both are also off by default. Without the experimental option, choosing a tab never moves existing items to change where a new item lands. The [15 auto-arrange scopes](docs/mono/POST_INSERT.md) apply to the tab that actually receives the item.
- **Window and prompts:** rebind F6, choose which prompts to show, and reopen the latest update notes. Text follows the game language (Chinese, English or Russian). Saved values do not change when the settings layout changes or a sub-option is hidden. For compatibility problems, diagnostics can be copied; another mod patching the same method is not by itself a conflict.

### Install and build

Use the verified four-file release package. With the game closed, put the package's `SmartInventoryArrange.Mono/` folder in the game's `Mods/` folder, and keep backups outside `Mods/`. Load the mod from one source only, and do not mix it with the old IL2CPP build. See the [release process](docs/mono/PROCESS.md) for the folder layout and acceptance checks.

Source, tools and tests are in [mono/](mono/). Start from the [maintenance entry point](docs/mono/START_HERE.md), set your local game path as described in [build and test](docs/mono/BUILD_TEST.md), and run the current checks. [Design decisions](docs/mono/DECISIONS.md) and the [settings visual guide](docs/mono/SETTINGS_VISUAL.md) define the behavioural and visual limits. The repository does not include game DLLs, fonts, saves, logs or blind-test material.

### Archive

The old IL2CPP source, tests, scripts and related files from the former repository root are kept under the tag `archive/il2cpp-final`, which points to the [GitHub main snapshot before the sync](https://github.com/xiepeixuan/SmartInventoryArrange/tree/188dfd1bd3e72437e860b589f1bd85c86bbc7487). To read them, use `git show archive/il2cpp-final:src/…` or check out the tag into a separate folder. They are not used to build the current version. Historical attribution and licences stay with the archive.
