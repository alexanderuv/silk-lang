# Pull Requests and Merging

## When to merge

A pull request merges only after every review round is complete, the last round raised no observations (nits included), and CI is green. An approval that still carries observations is not ready to merge.

## Big features are stacked

Split a feature too large to review as one pull request into a stack of pull requests, each building on the one below it and each reviewable on its own. Every pull request in a stack meets the merge rule above.

## Stacks are managed only with `gh stack`

Use the `github/gh-stack` extension for every stack operation:

- `gh stack init` and `gh stack add` to build the stack
- `gh stack submit` to open its pull requests
- `gh stack sync` or `gh stack rebase` to bring its branches up to date
- `gh stack merge` to merge it

Never rebase, retarget or force-push stack branches by hand with `git rebase` or `git push --force`.

## In a non-interactive shell

Pass `--auto` to `gh stack submit` (with `--open` for ready-for-review pull requests instead of drafts) and `--yes` to `gh stack merge`. If `gh stack sync` reports that the local and remote stacks have diverged, stop and ask instead of resolving it by hand.
