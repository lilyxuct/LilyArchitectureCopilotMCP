import { apiScope, msal, msalReady } from "./authConfig";

// Send an API request using an access token for the active account.
export async function apiFetch(url, options = {}) {
  await msalReady;

  const account = msal.getActiveAccount();

  if (!account) {
    throw new Error("Please sign in before calling the API.");
  }

  // MSAL uses its cache or refreshes the token when possible.
  // If interaction is required, the error is surfaced to the caller.
  const token = await msal.acquireTokenSilent({
    account,
    scopes: [apiScope],
  });

  const headers = new Headers(options.headers);
  headers.set("Authorization", `Bearer ${token.accessToken}`);

  return fetch(url, {
    ...options,
    headers,
  });
}