# Workflow

How work goes from a decision to a finished vertical, and which document has the rules for each stage.

| Stage | What happens | Rules |
|-------|--------------|-------|
| Decide | The owner settles the language question. The spec records the decision and its reason, and the vertical's issue the details | [specs.md](specs.md) |
| Plan | The roadmap orders the verticals, one GitHub issue each | [plan/README.md](../../plan/README.md) |
| Triage | Every other issue gets a category and a state | [triage-labels.md](triage-labels.md), `/triage` |
| Split | A vertical becomes an epic, with one sub-issue per slice | [Verticals](#verticals) below |
| Build | One implementer per sub-issue, test-first, on its own branch | `/implement`, `/implement-epic` |
| Review and merge | A fresh reviewer reads every pull request until nothing is left, except one that is proven to only move code | [pull-requests.md](pull-requests.md) |
| Hunt | A fresh agent tries to break the finished vertical, and every bug it finds is fixed | `/implement-roadmap` |

`/implement-roadmap` runs the stages from Split to Hunt for one vertical after another.

## Verticals

- **Acceptance criteria.** They are in one comment on the vertical's issue, headed "Acceptance criteria" and numbered `V4-01`, `V4-02` and so on. The comment also has the exact texts of the new diagnostics, and lists what belongs to other verticals. The issue's body links to it.
- **Source of truth.** For what is built, it is the code with its tests. For what isn't, it is the vertical's issue with its criteria. The spec only gives direction ([specs.md](specs.md)). Until a doc on the list in `scripts/check-docs.py` is rewritten, what it says about unbuilt features counts too.
- **Conflicts.** When the code or the criteria go against a decision in the spec, one of them is wrong. Ask the owner which, unless it is plainly a bug.
- **Sub-issues.** A slice links to the criteria it delivers instead of copying them. Its pull request also delivers the rows of the diagnostics table that its criteria can cause, and the tests that the vertical asks of every part.
- **Slices and bugs.** The label `slice` marks a planned part of a vertical. A sub-issue without it is a bug, or other work that the vertical needs done first.
- **Waiting.** A vertical's sub-issues wait until that vertical is the one being built, even when they are labelled ready for an agent. To enforce this, the verticals it depends on block those that nothing else blocks. An issue without a parent waits only for what blocks it.
- **Decisions.** Work on a vertical starts only when it has its criteria and no decision is left in its issue or the spec.
- **Done.** A vertical is done when every criterion is ticked, and a criterion is ticked only after someone who did not build it has seen it work on main.
- **Bugs.** Known bugs are fixed before a vertical starts, and the bugs found in it before the next one does.
