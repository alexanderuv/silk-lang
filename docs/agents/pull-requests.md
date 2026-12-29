# Pull Requests and Merging

- **Merging.** A pull request merges when its last review round raised no observations, nits included, and CI is green together with whatever related work has reached the base branch since. The review covers the design as well as the code.
- **The language belongs to the owner.** A pull request that changes `docs/lang-spec/` or `grammar/silk.ebnf` merges only after the owner, a human, has approved that pull request. The owner says so to the agent that merges: agents use the same GitHub account, so a comment or review there proves nothing. An approval of the work it belongs to doesn't count either, and a later change to these files needs a new one.
- **Size.** At most 1,000 lines change, added and deleted together, tests and documentation included. Work that doesn't fit becomes a stack of pull requests, each reviewable on its own. Only the rewrite of a doc on the list in `scripts/check-docs.py` may be larger.
- **Findings that don't fit.** What the pull request breaks, and what its issue asks for, is fixed in it. Any other finding that would take it over the limit may move to an issue of its own, under the same parent, and then counts as settled. A design finding never moves: its redesign merges first.
- **Moves.** Moving code and changing it never share a pull request. One that `scripts/move-only.py` proves to be only a move needs no review. The proof goes into the pull request, and whoever merges runs the script again.
- **Stacks** are managed only with `gh stack`, never by rebasing, retargeting or force-pushing their branches by hand.
