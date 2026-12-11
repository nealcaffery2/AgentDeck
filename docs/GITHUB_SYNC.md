# GitHub accounts and repository sync

Open **GitHub** in the top bar or through Connectors. This integration supports multiple GitHub.com accounts and multiple repository checkouts. It does not upload AgentDeck's private chat database or credentials.

1. Use saved GitHub CLI logins, sign in through the browser, or add an access token. Browser sign-in needs GitHub CLI installed. Token entry also works without GitHub CLI. Tokens are validated against GitHub and encrypted with Windows DPAPI for the current Windows user.
2. Select an account and load its repositories. The list includes repositories where that account is an owner, collaborator or organization member, up to 2,000 repositories. Filter the list, then connect the repository root of an existing checkout or clone into a new folder. Existing clone destinations are preserved.
3. Link the repository to the current chat, or choose a default repository in an agent's editor. New chats with that agent inherit its repository and folder. Existing chats retain their own links. Changing a chat's folder clears its old repository link.
4. Check status, Fetch, Pull safely or Push commits. Ahead/behind counts describe the last fetched GitHub branch, not a live subscription.
5. To publish file changes: check status, select files, review the diff, enter a message and commit. Then push. Nothing is selected automatically, and commit is separate from publishing.

Account selection during sync does not switch GitHub CLI's active account. A new browser sign-in is performed by GitHub CLI and may change its own active login. Imported credentials are stored independently; reconnect after revoking or rotating them. Disconnect removes the account from AgentDeck while preserving local files and repository links.

Git receives credentials through a child-process environment header scoped to GitHub.com. Tokens are absent from remote URLs and command arguments. Redirects and Git URL rewrites are blocked for authenticated sync; repository identity is checked first. HTTPS operations use the selected account even if the existing checkout's remote uses SSH. GitHub Enterprise hosts are not supported by this panel yet.

Pull requires a clean checkout and a fast-forward update. Divergence, conflicts, missing branches, protected branches and authentication failures remain visible for the owner to resolve. AgentDeck does not force-push, reset, stash or automatically resolve conflicts. Push publishes existing commits and currently requires a clean checkout. A new remote branch can be published with Push commits.

Commit checks the selected files again immediately before staging. Changed reviews are rejected. Unrelated staged files remain outside the commit. Private environment/key files and detected credentials are blocked. Review is limited to 100 selected files, 5 MB per file and a 300 KB diff. Larger or specialized commits can be made in a Git client. Git hooks are disabled for these panel operations; server-side branch protections still apply. Ordinary text-pattern credential detection is not a comprehensive secret scanner.

Chat requests such as “git status” or “push my commits to GitHub” receive real `github_status` and `github_sync` tools, scoped to that chat's linked repository. Pull and push require one-time review outside Full mode. These tools never create commits or accept an arbitrary repository path or account.

Verification uses disposable local Git repositories for real commits, fast-forward updates, rejected divergence, dirty files, stale reviews, account mismatches, credential blocking and preserved staged changes. Native WPF render checks cover 960, 1440 and 3440 DIP. Live saved-account discovery, API identity validation and repository listing passed for one existing account (42 repositories). Browser OAuth, a second real account and live publication through this new panel still require owner validation; fixture tests do not establish those results.

References: [GitHub CLI named-account tokens](https://cli.github.com/manual/gh_auth_token), [saved authentication status](https://cli.github.com/manual/gh_auth_status), [GitHub repository listing](https://docs.github.com/en/rest/repos/repos#list-repositories-for-the-authenticated-user).
