# Pull Requests and Merging

## When to merge

A pull request merges only after every review round is complete, the last round raised no observations (nits included), and CI is green. An approval that still carries observations is not ready to merge. The review covers the design as `/system-design` describes it, and a design finding blocks the merge. Only a pull request that is proven to [move code and nothing else](#moves-are-apart-from-changes) needs no review.

When a related change reached the base branch after the last CI run, bring the pull request up to date with `gh pr update-branch`, and wait for CI on the new head. That tests the two together.

## Moves are apart from changes

Moving code and changing code never share a pull request. One that only moves methods is merged without a review, because a script proves that nothing else happened:

```bash
scripts/move-only.py origin/<the pull request's base branch>
```

- **What may move:** whole methods, between files of the same class or struct that are in one project and have the same `using` lines.
- **Files:** the file they go to may be new, with the class declared exactly as in another file and no comment on it, and the one they leave may go when nothing but such a declaration is left in it. A file without a partial type may also get another name or folder within its project. Nothing else may differ, comments included.
- **The proof** is the line `MOVE ONLY: ...` with the two commits. Put it in the pull request. Whoever merges runs the script again on the exact head, and CI has to be green as well.
- **`NOT PROVEN`** means a review like any other. That also happens to some real moves, such as those of fields, whose order can matter.
- **A method that goes to another class is a change,** since its callers and what it can use change. Do the plain moves first, in a pull request of their own, so that the reviewed one shows only the change.

## At most 1,000 lines

A pull request changes at most 1,000 lines: added and deleted lines together, with tests and documentation. Estimate the size before you build. When the work will not fit in one pull request, build it as a stack.

Only a pull request that rewrites one doc from the list in `scripts/check-docs.py` may be larger, so that the doc can be read as a whole. It has that doc and what the rewrite needs, such as missing tests ([specs.md](specs.md)).

The limit holds through review as well. When fixing every finding would take the pull request over it, fix what the pull request breaks and what its own issue asks for, and move each other finding to an issue of its own, under the same parent if there is one. A finding that has moved counts as settled.

A design finding never moves: its redesign merges first, in a pull request of its own. If the fixes that must stay do not fit, split the pull request into a stack.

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
