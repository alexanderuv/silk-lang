---
name: implement-epic
description: "Implement an epic's sub-issues in parallel lanes, one fresh /implement subagent per issue, and merge them. Use when the user asks to build an epic, or when another skill says to."
---

# Implement epic

An **epic** is an issue whose sub-issues, and the blocking edges between them, lay out all of its work. You build it in **lanes**, 4 unless the user gives another number: each lane holds one sub-issue, built by an implementer subagent of its own. You check the epic, fill the lanes, and merge.

## 1. Check the epic

The epic is executable when it has sub-issues and every open one is triaged, as ready for an agent or ready for a human. Otherwise, move the epic's triage state to needing triage, tell the user what is missing, and stop.

## 2. Fill the lanes

Each lane has a worktree, `.claude/worktrees/lane-1`, `lane-2` and so on, that it keeps from one issue to the next, build output included. Create a missing one from the main checkout: fetch, then `git worktree add --detach .claude/worktrees/lane-<n> origin/main`. Every agent works in a lane; the main checkout is only for merging and pulling.

A lane is free when no agent works in it, nothing in it is uncommitted, and it is on no branch. Work that you find in any other lane stays: continue its issue in that lane, or ask the user about it.

An agent works in the folder it is started from. Fill one lane at a time: `cd` into it in a Bash call of its own, check with `pwd` that you are there, start the agent, and `cd` back to the main checkout. Start it without worktree isolation, which would give it a new worktree instead of the lane. Continue an agent the same way, from inside its lane, and name the lane's full path in the message.

The **frontier** is every open sub-issue whose blockers are all closed, that no lane holds, and that no one else has claimed. For each free lane, claim the next issue on the frontier that is ready for an agent, and start a new implementer for it, in the background and in that lane, with the prompt `/implement <issue URL>` and nothing else.

A new issue always gets a new implementer: continue one only about its own pull request. Keep the lanes within the repo's limit on open pull requests, and count the free slots again on each hand-back. When no lane is running and none can start while sub-issues stay open, tell the user what each open one waits on, and stop.

## 3. Merge

An implementer hands back once its pull request's review approves. Merge it as the repo's rules say; when they ask for the user's approval, get it first. When it can't merge, because CI fails or it conflicts with or falls behind the main branch, send it back to its implementer. When it hands back a pull request that can't open yet, send it back once a slot is free. When it hands back a decision for the user, such as a decline its reviewer rejected, ask the user and pass the answer on in their words.

Once it merges, check its sub-issue closed. If anything in the lane is uncommitted, send that back to its implementer first. Then reset the lane: fetch, `git switch --detach origin/main`, and delete the merged branch with `git branch -D`, and on the remote. Fill it again.

**Done when:** every sub-issue is closed. Close the epic, unless the repo's rules ask for more before that, and report each sub-issue with the pull request that closed it.
