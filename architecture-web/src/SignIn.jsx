import { useEffect, useState } from "react";
import { apiScope, msal, msalReady } from "./authConfig";

export default function SignIn() {
  const [account, setAccount] = useState(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");

  useEffect(() => {
    let mounted = true;

    async function loadAccount() {
      try {
        await msalReady;

        if (mounted) {
          setAccount(msal.getActiveAccount());
        }
      } catch (error) {
        if (mounted) {
          setError(`Authentication initialization failed: ${error.message}`);
        }
      }
    }

    loadAccount();

    return () => {
      mounted = false;
    };
  }, []);

  async function signIn() {
    setBusy(true);
    setError("");

    try {
      await msalReady;

      const result = await msal.loginPopup({
        scopes: [apiScope],
      });

      if (!result.account) {
        throw new Error("Sign-in returned no account.");
      }

      // apiFetch uses this account when requesting API tokens.
      msal.setActiveAccount(result.account);
      setAccount(result.account);
    } catch (error) {
      setError(`Sign-in failed: ${error.message}`);
    } finally {
      setBusy(false);
    }
  }

  return (
    <section>
      {account ? (
        <p>Signed in as {account.username}</p>
      ) : (
        <button type="button" onClick={signIn} disabled={busy}>
          {busy ? "Signing in..." : "Sign in"}
        </button>
      )}

      {error && <p role="alert">{error}</p>}
    </section>
  );
}