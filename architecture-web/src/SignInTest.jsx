import { useState } from "react";
import { apiScope, msal, msalReady } from "./authConfig";
import { apiFetch } from "./apiFetch";

export default function SignInTest() {
  const [message, setMessage] = useState("");
  const [busy, setBusy] = useState(false);

  async function signInAndTest() {
    setBusy(true);
    setMessage("");

    try {
      await msalReady;

      // Sign in and request the API's delegated permission.
      const login = await msal.loginPopup({
        scopes: [apiScope],
      });

      if (!login.account) {
        throw new Error("Sign-in returned no account.");
      }

      // Other API requests can now use this account to acquire tokens.
       msal.setActiveAccount(login.account);

    //   // Get an access token for this API, not an ID token.
    //   const token = await msal.acquireTokenSilent({
    //     account: login.account,
    //     scopes: [apiScope],
    //   });

      const response = await apiFetch("/api/me");

      if (!response.ok) {
        throw new Error(
          `API authentication failed: HTTP ${response.status}`
        );
      }

      const result = await response.json();

      if (!result.authenticated) {
        throw new Error("The API did not confirm authentication.");
      }

  setMessage(
  `Signed in as ${login.account.username}. ` +
  `Tenant: ${result.tenantId}; object ID: ${result.objectId}`
);
    } catch (error) {
      setMessage(`Sign-in test failed: ${error.message}`);
    } finally {
      setBusy(false);
    }
  }

  return (
    <section>
      <h2>Sign-in test</h2>
      <button type="button" onClick={signInAndTest} disabled={busy}>
        {busy ? "Signing in..." : "Sign in and test API"}
      </button>
      {message && <p role="status">{message}</p>}
    </section>
  );
}