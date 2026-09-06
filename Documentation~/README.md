# Mortise documentation

Design records and working notes. `README.md` at the repository root is the user-facing
documentation; this folder is for people changing Mortise rather than using it.

Unity ignores any folder whose name ends in `~`, so nothing here is imported, gets a `.meta`
file, or reaches a build.

## Designs

| Design | Date | Status |
|--------|------|--------|
| [Mortise — Neovim inside the Unity Editor](design/2026-09-06-mortise-design.md) | 2026-09-06 | **Approved, unbuilt** — plan at [plans/2026-09-06-mortise-v1.md](plans/2026-09-06-mortise-v1.md) |

## House rules for this folder

The same as Gantry's, because the two packages are maintained together:

**One design per file, named `design/YYYY-MM-DD-topic.md`.** The date is when it was
written, not when it shipped, and it never changes. A plan that implements a design shares
its date and slug under `plans/`.

**Every design carries a status line, and a status that has gone stale is a bug.** When a
design ships, is abandoned, or is superseded, correct its header in the same change.

**Say what a document is not.** Each design carries a "Reading it" note naming the Neovim,
Unity and sibling-package versions it was written against.

## What is deliberately not here

**Anything the code explains better.** Source comments cite the defect a decision came
from; the design says what was built and why the shape is that shape.

**A changelog.** Root `CHANGELOG.md` owns that.
