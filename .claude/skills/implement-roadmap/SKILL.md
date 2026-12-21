---
name: implement-roadmap
description: Implement the roadmap's verticals one by one, in dependency order, each as an epic with bug fixing before and after it.
disable-model-invocation: true
---

# Implement roadmap

The roadmap is the table of **verticals** in `plan/README.md`. You take them one at a time: fix what is broken, split the vertical into an epic, build it with /implement-epic, then **hunt** for bugs until none are left. You never write compiler code yourself. How a vertical is written down, and when it is done, is in `docs/agents/workflow.md`.

Build every vertical up to the one the user names, or only the next one if they name none.

## 1. Pick the vertical

Take the first open vertical in the table whose dependencies are all closed. If it is already split, continue from where its sub-issues stand.

It is ready when it has acceptance criteria and neither its body nor the spec leaves it a decision. When it is not ready, tell the user what has to be settled, and stop.

## 2. Collect the bugs

Bugs are fixed before anything is built on them. Collect the vertical's blockers and every open issue labelled `bug` that can be fixed without a later vertical. Each must be triaged as ready for an agent; ask the user about one that is not.

Leave a bug that belongs to a slice, because the slice replaces the broken code, to that slice.

## 3. Split it into slices

Cut the vertical into **slices**. A slice is a behavior that works from source to running program, small enough for one pull request to be reviewed properly. Cut against the code as it is now, and put the slices that others build on first.

A slice's issue points at its content and repeats none of it:

- a title that names the behavior
- one or two sentences on what works afterwards
- links to the criteria it delivers, by number

Give each criterion to exactly one slice, the one that completes it. Where two slices each complete a part, name the part in both. The last slice completes what spans the whole vertical, such as the done-when program and the documentation.

Show the user the bugs from step 2 and the slices: title, criteria, what each waits for, and which can run side by side. Wait for their approval. Then make the bugs and the slices sub-issues of the vertical, with blocking edges. Every bug blocks the slices that wait for nothing else, so the bugs come first. Label the slices as ready for an agent, and the vertical as an epic.

**Done when** a script confirms that every criterion of the vertical is in one slice.

## 4. Build it

Run /implement-epic on the vertical. It leaves the vertical open for step 5.

When an implementer asks a question that the spec does not answer, the user decides. Put the answer into the spec and the criteria before the implementer continues.

## 5. Hunt

Start a fresh hunter subagent, in a worktree of the newest main, that has seen none of the work. Give it the vertical's URL and this job:

> Try to prove that this vertical is not done. Run every acceptance criterion through the compiler yourself and look at the result, whatever the tests say. Then write programs of your own that combine this vertical with everything before it, and look for crashes, wrong output, output that fails ILVerify, wrong or missing diagnostics, and disagreement with the spec. Report each bug with the smallest program that shows it, what happens, and the rule or criterion that says what should happen. List the criteria you confirmed. Change nothing in the repo.

Reproduce each reported bug. File each real one as a sub-issue of the vertical, labelled as a bug and ready for an agent, and run /implement-epic again. A bug that only a later vertical can fix goes on that vertical's issue instead.

Hunt again with a new hunter until a hunt finds no bug. If the third hunt still finds some, show the user what keeps going wrong and ask how to continue.

## 6. Close it

Tick every criterion that a hunter confirmed. When all are ticked, bring the roadmap's current state up to date through a pull request, and close the vertical.

Then report to the user: the programs that work now and how to try them, the bugs the hunts found, and anything that turned out different from the plan. If the next vertical is one they asked for, add its bugs and slices from steps 1 to 3, so that one approval covers both the pause and the split.
