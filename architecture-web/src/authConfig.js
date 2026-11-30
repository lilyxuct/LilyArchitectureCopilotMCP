import { PublicClientApplication } from "@azure/msal-browser";

// These IDs are public identifiers, not client secrets.
const tenantId = "b77e6a7e-4e27-4b6e-9f9c-19e7f2dbe4cd";
const webClientId = "f00d7e1f-ed82-4706-a632-2882bb2a2088";
const apiClientId = "e1d0d9d1-978d-4eb9-8f95-1e26852c22bc";

export const apiScope = `api://${apiClientId}/access_as_user`;

export const msal = new PublicClientApplication({
  auth: {
    clientId: webClientId,
    authority: `https://login.microsoftonline.com/${tenantId}`,
    redirectUri: "http://localhost:5173/redirect.html",
  },
});

// Start initialization when the module loads, before any sign-in call.
export const msalReady = msal.initialize();