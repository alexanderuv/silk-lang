# Pull Requests and Merging

## When to merge

A pull request merges only after every review round is complete, the last round raised no observations (nits included), and CI is green. An approval that still carries observations is not ready to merge. The review covers the design as `/system-design` describes it, and a design finding blocks the merge.

When a related change reached the base branch after the last CI run, bring the pull request up to date with `gh pr update-branch`, and wait for CI on the new head. That tests the two together.

## At most 1,000 lines

A pull request changes at most 1,000 lines: added and deleted lines together, with tests and documentation. Estimate the size before you build. When the work will not fit in one pull request, build it as a stack.

The limit holds through review as well. When fixing every finding would take the pull request over it, fix what the pull request breaks and what its own issue asks for, and move each other finding to an issue of its own, under the same parent if there is one. A finding that has moved counts as settled. A design finding never moves: its redesign merges first, in a pull request of its own. If the fixes that must stay do not fit, split the pull request into a stack.

## Big features are stacked

Split a feature that does not fit into one pull request into a stack of pull requests, each building on the one below it and each reviewable on its own. Every pull request in a stack meets the size limit and the merge rule above.

## Stacks are managed only with `gh stack`

Use the `github/gh-stack` extension for every stack operation:

- `gh stack init` and `gh stack add` to build the stack
- `gh stack submit` to open its pull requests
- `gh stack sync` or `gh stack rebase` to bring its branches up to date
- `gh stack merge` to merge it

Never rebase, retarget or force-push stack branches by hand with `git rebase` or `git push --force`.

## In a non-interactive shell

Pass `--auto` to `gh stack submit` (with `--open` for ready-for-review pull requests instead of drafts) and `--yes` to `gh stack merge`. If `gh stack sync` reports that the local and remote stacks have diverged, stop and ask instead of resolving it by hand.
