# Claude tokens

A personal token lets Claude (Code, Desktop, or a script) sign in as you. With it, Claude can do only what your roles allow.

**Where:** the account menu (top right) › **Claude tokens**. **Who:** every signed-in user, for their own tokens. An administrator can also see and switch off anyone's tokens through the API (see [Users](../users-and-rights/users.md)).

Configuration: `tbl_user_token`. Each row holds the user, the token's name, the SHA-256 hash of the token, its first 7 characters, when it was made, when it was last used and when it ends (`expires_on`, empty: no end date). The token itself is never kept.

## Actions

### Make a token

Steps:
1. Open **Claude tokens**.
2. Type a name, for example "Claude Desktop".
3. Choose **Valid for**: 30 days, **90 days** (the default), 1 year, or No end date.
4. Press **Make a token**.
5. Copy the token with **Copy**. It starts with `GE_` and is shown only this once.

Result: the token works until its end date, or until it is switched off. After its end date it no longer signs in (401); make a new one. Requests that carry it (`Authorization: Bearer GE_…`) are signed in as you, with your roles and rights, exactly as on the screens. That includes the menu, categories, document types, approval limits and places. Its last use is recorded at most every five minutes.

Refused when:
- "A token's name has up to 60 characters."
- "A token works for 1 to 3650 days, or until it is switched off."

API: `POST /account/tokens` with `name` and `days` (1–3650; leave it out for no end date). The answer holds `value`, the token, once. MCP: `tokens` with `action: make`, `days` (default 90, 0 for no end date).

### See your tokens

Result: name, first characters, when made, when last used and when it ends ("Expired" once passed). Never the token itself.

API: `GET /account/tokens`

### Switch a token off

Steps:
1. Press **Switch off** on the token.

Result: it stops working at once. Nothing is deleted.

Refused when: "There is no such token."

API: `DELETE /account/tokens/{id}`

## The first administrator's token

`create-company` makes a token named "Claude (first)" for the first administrator and prints it once, with the first password. It has no end date: switch it off once the administrator has made their own. It works at once, even before the administrator has chosen their own password. See [Create a company](../getting-started/create-a-company.md).

## Keep it safe

Treat a token like a password. A switched-off user, or one locked out by wrong passwords, can't use their tokens.

## Related

- [Gamma ERP with Claude](README.md)
- [Sign in](../getting-started/sign-in.md)
