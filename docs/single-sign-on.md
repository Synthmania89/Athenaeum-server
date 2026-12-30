# Sign in with one account

Two ways: with a provider of accounts such as [Authentik, Keycloak or Authelia](#with-openid-connect), or [from a website of yours](#from-a-website-of-yours) that already has members.

## With OpenID Connect

For Authentik, Keycloak, Authelia, Pocket ID, Google and every other provider of OpenID Connect (server 4.1).

1. At the provider, make an application of the kind *web*, *confidential*, with the *authorization code* flow. Its return address is that of your server, followed by `/api/auth/oidc/back`:
   `https://books.example.com/api/auth/oidc/back`.
2. In **Administration › Settings › Single sign-on (OpenID Connect)**: the address of the provider (*issuer*), the identifier and the secret of the application, and the name for the button of the sign-in page. Write the **public address
   of the site** too, in the same page.

| | |
|---|---|
| *Make the account at the first sign-in* | whoever has an account at the provider receives one here. Off: only those who linked theirs first, in **My profile › My account** |
| *Group of the administrators* | those who are in it are administrators here. The provider has to send the claim `groups` |
| *Link an account from here that has the same name* | only if nobody can choose their own name at the provider. It never links an administrator |

The secret stays on the server and is never shown again. Everybody can still sign in with their password from here, if they have one.

# From a website of yours

A website that already has members can let them into Athenaeum without a second password. Both share one key:
`token-secret.txt`, in Athenaeum's data folder. **It can sign anybody in as an administrator: it must never leave the two
servers.**

## A pass

```
body = base64url({"uid": 12, "name": "Lea", "role": "user", "exp": <Unix time>})
pass = body + "." + base64url(HMAC-SHA256(body, key))
```

Put it in the cookie `ath_token` (same domain), or send it as `Authorization: Bearer`. `uid` is the member's number on the
website, below 1,000,000 (higher numbers are for the accounts made in Athenaeum). `role` is `user` or `admin`. The account is made at the first visit.

## Athenaeum's own sign-in page

In **Settings › General**: `auth.portalUrl` is the page of the website that sends people back to Athenaeum, `auth.portalName`
its name on the button (empty for a neutral text). Members can also type their website password in Athenaeum, if the website answers this question at
`auth.portalVerifyUrl` (https only; left empty, it is the sign-in page's address with `verify` in place of `login`):

```
POST {"username": "...", "password": "...", "ts": <Unix time>}
X-Athenaeum-Signature: <HMAC-SHA256 of the body, with the key, in hexadecimal>
```

| Answer | |
|---|---|
| `{"ok": true, "id": 12, "name": "Lea", "role": "user"}` | right password |
| `{"ok": false}` | wrong password |
| `{"ok": false, "setup": true}` | the member has not chosen a password yet |
| `{"ok": false, "locked": 15}` | too many tries, again in 15 minutes |

The website must refuse (403) a question that is badly signed or more than two minutes old, and limit the number of tries.
