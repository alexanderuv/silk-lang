---
name: implement-roadmap
description: Implement the roadmap's verticals one by one, in dependency order, each as an epic with bug fixing before and after it.
disable-model-invocation: true
---

# Implement roadmap

The roadmap is the table of **verticals** in `plan/README.md`. You take them one at a time: fix what is broken, split the vertical into an epic, build it with /implement-epic, then **hunt** for bugs until none are left. You never write compiler code yourself. How a vertical is written down, and when it is done, is in `docs/agents/workflow.md`.

Build the verticals the user asks for, with the ones they depend on, or only the next one if they ask for none.

## 1. Pick the vertical

Take the first of these that is open and whose dependencies in the table are all closed; its other blockers are for step 2. It is ready to start when it has its acceptance criteria and no decision is left open. Otherwise, tell the user what has to be settled, and stop.

Work only on this vertical's sub-issues until it is closed. Those of later verticals wait, even when they are labelled ready.

## 2. Collect the bugs

Bugs are fixed before anything is built on them. Collect the vertical's open blockers and whatever blocks them, its sub-issues that are not slices, and every open issue labelled `bug` that belongs to no other vertical and can be fixed without a later one. Each must be triaged as ready for an agent; ask the user about one that is not.

When a slice replaces the broken code, the slice blocks the bug, and its issue says that it closes the bug.

## 3. Split it into slices

Cut the vertical into **slices**. A slice is a behavior that works from source to running program, small enough for one pull request within the repo's size limit. Cut against the code as it is now, and put the slices that others build on first.

A slice's issue points at its content and repeats none of it:

- a title that names the behavior
- one or two sentences on what works afterwards
- links to the criteria it delivers, by number

Give each criterion to the slice that completes it. Where two slices each complete a part, name the part in both. The last slice completes what spans the whole vertical, such as the done-when program, and the line or two about it in the roadmap.

A vertical may be split long before it is built. Compare such a split with the code as it is now, change what no longer fits, and add what is missing.

Show the user the bugs from step 2 and the slices: title, criteria, what each waits for, and which can run side by side. Wait for their approval, unless they already approved exactly this split. Then make the bugs and the slices sub-issues of the vertical, with blocking edges. Every bug that no slice closes blocks the slices that wait for nothing else, so the bugs come first. When the vertical is split before its turn, the verticals it depends on block those that nothing else blocks. Label the slices and the vertical as /triage says: the slices as enhancements ready for an agent, the vertical as an epic. Each slice also gets the label `slice`.

**Done when** a script confirms that no criterion of the vertical is missing from the slices, and that every bug and slice is a sub-issue with its blocking edges.

## 4. Build it

Run /implement-epic on the vertical. It leaves the vertical open for step 5.

When an implementer asks a question that the criteria and the spec do not answer, the user decides. Put the answer into the criteria, and have the implementer cover it with a test. Only a decision that `docs/agents/specs.md` lets into the spec goes there too.

## 5. Hunt

Start a fresh hunter subagent that has seen none of the work, in a free lane of /implement-epic. Reset the lane to the newest main first. Give it the vertical's URL and this job:

> Try to prove that this vertical is not done. Run every acceptance criterion through the compiler yourself and look at the result, whatever the tests say. Then write programs of your own that combine this vertical with everything before it, and look for crashes, wrong output, output that fails ILVerify, wrong or missing diagnostics, and disagreement with a decision in the spec. A corner case that the spec does not mention is no disagreement. Report each bug with the smallest program that shows it, what happens, and the criterion or decision that says what should happen. List the criteria you confirmed. Change nothing in the repo. Keep your scratch files in one folder named after the vertical's issue.

Reproduce each reported bug in the hunter's lane, then delete the hunter's scratch folder. File each real one that has no issue yet as a sub-issue of the vertical, labelled as a bug and ready for an agent, and run /implement-epic again. A bug that only a later vertical can fix becomes a sub-issue of that vertical instead, blocked by the verticals that one depends on.

Hunt again with a new hunter until a hunt confirms every criterion and adds no sub-issue to this vertical. If the third hunt does not, show the user what keeps going wrong and ask how to continue.

## 6. Close it

Tick every criterion that a hunter confirmed. When all are ticked, close the vertical.

Then have a fresh agent review the design of the code that the vertical changed most, as /system-design says under "Reviewing a whole codebase". Show the user its findings with the report; file each one they accept as an issue that blocks the next vertical, ready for an agent.

Then report to the user: the programs that work now and how to try them, the bugs the hunts found, and anything that turned out different from the plan. If the next vertical is one they asked for, add its bugs and slices from steps 1 to 3, and wait for one approval of both, even if they approved that split before.
