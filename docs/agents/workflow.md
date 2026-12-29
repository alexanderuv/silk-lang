# Workflow

`/implement-roadmap` builds the verticals one after another, and has the steps. This is what everybody who works on one needs to know:

- **Acceptance criteria** are in one comment on the vertical's issue, linked from its body and numbered `V4-01`, `V4-02` and so on, with the texts of the new diagnostics and what belongs to other verticals. A sub-issue links to the criteria it delivers. Its pull request also delivers the diagnostics that these can cause, and the tests that the vertical asks of every part.
- **Source of truth.** For what is built, it is the code with its tests. For what isn't, it is the vertical's issue. The spec only gives [direction](specs.md), but until a doc on the list in `scripts/check-docs.py` is rewritten, what it says about unbuilt features counts too.
- **Conflicts.** When the code or the criteria go against a decision in the spec, ask the owner which is wrong, unless it is plainly a bug.
- **Waiting.** The sub-issues of a later vertical wait, even when they are labelled ready for an agent.
- **Done.** A vertical is done when somebody who did not build it has seen every criterion work on main, and ticked it.
