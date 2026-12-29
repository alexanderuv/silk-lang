---
name: implement
description: "Implement an issue, spec or set of tickets end to end: build it test-first, open its pull request, and take it through review until approved. Use when handed work to implement."
---

Implement the work described by the spec, tickets or issue you were given. Branches, pull requests and reviews follow the repo's rules.

Fetch, then work on a branch of your own from the newest code the work builds on; where a branch or pull request for the work already exists, continue it. Use /tdd where possible, at pre-agreed seams.

Before you write code, load /system-design and answer its questions. When the design is wrong for the work, change the design first, or hand back with the question. Never patch around it.

Change the repo only in the worktree you start in, never in the main checkout. If you start in the main checkout, hand back when a coordinator started you, and otherwise work in a free lane of /implement-epic. Note the worktree's path with `pwd`. Whenever you are continued after a stop, you may wake up in another folder: from then on begin every Bash command with `cd <that path> &&`, and use absolute paths under it for files. Give the reviewer the path and this rule.

Keep every scratch file, copy of the repo and build output that is outside your worktree in one folder named after the issue, and have the reviewer use it too.

Run typechecking and the tests for the code you change regularly, and leave the full test suite to CI. Tell the reviewer the same.

Commit your work, and open a pull request.

## Review

Start a fresh reviewer agent on the pull request. Have it load /system-design and review the design first, against the whole module and not only the diff; a design finding blocks the merge like a bug does. Fix every finding, nits included, except one that the repo's size limit moves to an issue of its own. When you think one is wrong, say why; if the reviewer insists, fix it or hand it back as a decision. Send each round back to the same reviewer, with what you fixed and what you dispute, until it approves with no observations left.

## Hand back

Delete the scratch folder once the review approves. Report the pull request and its approved head to whoever gave you the work, and stop: the merge is theirs. Hand back early with any decision only they can make, or when the pull request can't open yet. When they send you back, because a slot opened, CI failed, or the pull request conflicts with or falls behind its base, open or fix it and take it through the same reviewer again.
