// Passkey (WebAuthn) helper functions for Benday.Identity.CosmosDb.UI

function isPasskeySupported() {
    return window.PublicKeyCredential !== undefined &&
        typeof window.PublicKeyCredential === 'function';
}

function base64UrlToBytes(base64url) {
    var base64 = base64url.replace(/-/g, '+').replace(/_/g, '/');
    while (base64.length % 4 !== 0) {
        base64 += '=';
    }
    var binary = atob(base64);
    var bytes = new Uint8Array(binary.length);
    for (var i = 0; i < binary.length; i++) {
        bytes[i] = binary.charCodeAt(i);
    }
    return bytes;
}

function bytesToBase64Url(bytes) {
    if (bytes instanceof ArrayBuffer) {
        bytes = new Uint8Array(bytes);
    }
    var binary = '';
    for (var i = 0; i < bytes.byteLength; i++) {
        binary += String.fromCharCode(bytes[i]);
    }
    return btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

function getAntiForgeryToken() {
    var tokenInput = document.querySelector('input[name="__RequestVerificationToken"]');
    return tokenInput ? tokenInput.value : '';
}

// True when the browser can offer passkeys in a text field's autofill
// dropdown (WebAuthn conditional mediation).
async function isPasskeyAutofillSupported() {
    if (!isPasskeySupported() ||
        typeof PublicKeyCredential.isConditionalMediationAvailable !== 'function') {
        return false;
    }

    try {
        return await PublicKeyCredential.isConditionalMediationAvailable();
    } catch (err) {
        return false;
    }
}

// What the browser's WebAuthn client supports, for example conditionalGet,
// immediateGet, and the signal methods. Empty when the browser cannot say.
// See https://www.w3.org/TR/webauthn-3/#enumdef-clientcapability.
async function getPasskeyCapabilities() {
    if (!isPasskeySupported() ||
        typeof PublicKeyCredential.getClientCapabilities !== 'function') {
        return {};
    }

    try {
        return (await PublicKeyCredential.getClientCapabilities()) || {};
    } catch (err) {
        return {};
    }
}

// True when the browser can check for a passkey on this device and show its
// sign-in chooser straight away, without a login page (immediate UI mode).
async function isPasskeyImmediateSignInSupported() {
    var capabilities = await getPasskeyCapabilities();
    return capabilities.immediateGet === true;
}

// Only one WebAuthn request can be pending at a time, so each login request
// aborts the one before it.
var passkeyLoginAbortController = null;

function serializePasskeyAssertion(credential) {
    if (credential.toJSON) {
        return JSON.stringify(credential.toJSON());
    }

    // Fallback manual serialization for browsers that don't support toJSON
    return JSON.stringify({
        authenticatorAttachment: credential.authenticatorAttachment,
        clientExtensionResults: credential.getClientExtensionResults(),
        id: credential.id,
        rawId: bytesToBase64Url(credential.rawId),
        response: {
            authenticatorData: bytesToBase64Url(credential.response.authenticatorData),
            clientDataJSON: bytesToBase64Url(credential.response.clientDataJSON),
            signature: bytesToBase64Url(credential.response.signature),
            userHandle: credential.response.userHandle ? bytesToBase64Url(credential.response.userHandle) : null
        },
        type: credential.type
    });
}

// Asks the browser for a passkey assertion and returns it as JSON.
// optionsJson: the request options from the server, already parsed.
// mode: optional. 'conditional' offers passkeys through autofill. 'immediate'
// shows the browser's sign-in chooser only when this device has a passkey for
// the site, and otherwise fails at once with a NotAllowedError.
async function getPasskeyAssertion(optionsJson, mode, abortSignal) {
    var options = PublicKeyCredential.parseRequestOptionsFromJSON(optionsJson);
    var request = { publicKey: options };

    if (mode === 'immediate') {
        // Browsers that do not know uiMode ignore it and show a modal prompt, so
        // check isPasskeyImmediateSignInSupported() first. An abort signal is not
        // allowed in this mode.
        request.uiMode = 'immediate';
    } else {
        if (mode) {
            request.mediation = mode;
        }

        if (abortSignal) {
            request.signal = abortSignal;
        }
    }

    return serializePasskeyAssertion(await navigator.credentials.get(request));
}

// mediation: optional. Pass 'conditional' to offer passkeys through autofill on
// an input with autocomplete="username webauthn" instead of showing a prompt.
// returnUrl is unused and kept for backward compatibility.
async function startPasskeyLogin(optionsEndpoint, returnUrl, mediation) {
    if (passkeyLoginAbortController) {
        passkeyLoginAbortController.abort();
    }

    var abortController = new AbortController();
    passkeyLoginAbortController = abortController;

    // Request assertion options from server
    var optionsResponse = await fetch(optionsEndpoint, {
        method: 'POST',
        headers: {
            'Content-Type': 'application/json',
            'RequestVerificationToken': getAntiForgeryToken()
        },
        signal: abortController.signal
    });

    if (!optionsResponse.ok) {
        throw new Error('Failed to get passkey options');
    }

    var optionsJson = await optionsResponse.json();

    return getPasskeyAssertion(optionsJson, mediation, abortController.signal);
}

async function startPasskeyRegistration(optionsEndpoint, registerEndpoint, passkeyName) {
    // Request creation options from server
    var optionsResponse = await fetch(optionsEndpoint, {
        method: 'POST',
        headers: {
            'Content-Type': 'application/json',
            'RequestVerificationToken': getAntiForgeryToken()
        }
    });

    if (!optionsResponse.ok) {
        throw new Error('Failed to get passkey creation options');
    }

    var optionsJson = await optionsResponse.json();

    // Parse and call WebAuthn API
    var options = PublicKeyCredential.parseCreationOptionsFromJSON(optionsJson);
    var credential = await navigator.credentials.create({ publicKey: options });

    // Serialize credential to JSON
    var credentialJson;
    if (credential.toJSON) {
        credentialJson = JSON.stringify(credential.toJSON());
    } else {
        // Fallback manual serialization
        credentialJson = JSON.stringify({
            authenticatorAttachment: credential.authenticatorAttachment,
            clientExtensionResults: credential.getClientExtensionResults(),
            id: credential.id,
            rawId: bytesToBase64Url(credential.rawId),
            response: {
                attestationObject: bytesToBase64Url(credential.response.attestationObject),
                clientDataJSON: bytesToBase64Url(credential.response.clientDataJSON),
                transports: credential.response.getTransports ? credential.response.getTransports() : []
            },
            type: credential.type
        });
    }

    // Submit registration to server
    var formData = new FormData();
    formData.append('CredentialJson', credentialJson);
    formData.append('PasskeyName', passkeyName || '');

    var registerResponse = await fetch(registerEndpoint, {
        method: 'POST',
        body: formData
    });

    return registerResponse;
}

// ---------------------------------------------------------------------------
// Quick sign-in (immediate UI mode)
//
// Lets a "Log in" link sign the user in on the spot when the browser already
// holds a passkey for the site. Mark the link with data-passkey-quick-signin:
//
//   <a href="/Account/Login" data-passkey-quick-signin>Log in</a>
//
// and load this script on the page. When the browser supports immediate UI mode
// and has a passkey, a click shows the browser's sign-in chooser. In every other
// case the link navigates to the login page as usual.
// ---------------------------------------------------------------------------

// Returns true when a sign-in was submitted, and false when the caller should
// send the user to the login page instead. Call it from a click handler.
async function startPasskeyQuickSignIn(loginUrl, returnUrl) {
    try {
        if (!(await isPasskeyImmediateSignInSupported())) {
            return false;
        }

        var url = new URL(loginUrl || '/Account/Login', window.location.href);

        if (url.origin !== window.location.origin) {
            return false;
        }

        if (!returnUrl) {
            returnUrl = url.searchParams.get('ReturnUrl') || url.searchParams.get('returnUrl');
        }

        var startUrl = new URL(url.pathname, url.origin);
        startUrl.searchParams.set('handler', 'PasskeyQuickSignIn');

        var startResponse = await fetch(startUrl, {
            headers: { 'Accept': 'application/json' },
            credentials: 'same-origin',
            cache: 'no-store'
        });

        if (!startResponse.ok) {
            return false;
        }

        var start = await startResponse.json();
        var credentialJson = await getPasskeyAssertion(start.options, 'immediate');

        var signInUrl = new URL(url.pathname, url.origin);
        signInUrl.searchParams.set('handler', 'PasskeySignIn');

        var form = document.createElement('form');
        form.method = 'post';
        form.action = signInUrl.pathname + signInUrl.search;
        form.style.display = 'none';

        var fields = {
            '__RequestVerificationToken': start.requestToken,
            'PasskeyCredentialJson': credentialJson,
            'PasskeyRememberMe': start.rememberMe ? 'true' : 'false'
        };

        if (returnUrl) {
            fields['ReturnUrl'] = returnUrl;
        }

        Object.keys(fields).forEach(function (name) {
            var input = document.createElement('input');
            input.type = 'hidden';
            input.name = name;
            input.value = fields[name];
            form.appendChild(input);
        });

        document.body.appendChild(form);
        form.submit();
        return true;
    } catch (err) {
        // No passkey on this device, the chooser was dismissed, or the request
        // failed. The login page handles all of these.
        return false;
    }
}

function enablePasskeyQuickSignIn(root) {
    var elements = (root || document).querySelectorAll('[data-passkey-quick-signin]');

    Array.prototype.forEach.call(elements, function (element) {
        if (element.passkeyQuickSignInEnabled) {
            return;
        }

        element.passkeyQuickSignInEnabled = true;

        element.addEventListener('click', function (event) {
            // Leave "open in new tab" and similar clicks alone.
            if (event.defaultPrevented || event.button !== 0 ||
                event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) {
                return;
            }

            var loginUrl = element.getAttribute('href') ||
                element.getAttribute('data-passkey-quick-signin') ||
                '/Account/Login';

            event.preventDefault();

            startPasskeyQuickSignIn(loginUrl, element.getAttribute('data-return-url'))
                .then(function (submitted) {
                    if (!submitted) {
                        window.location.href = loginUrl;
                    }
                });
        });
    });
}

// ---------------------------------------------------------------------------
// Signal API
//
// Tells the browser's passkey provider what the server knows, so that it stops
// offering passkeys the server no longer accepts and shows the current user
// name. Each function resolves to false when the browser lacks the method.
// See https://www.w3.org/TR/webauthn-3/#sctn-signal-methods.
// ---------------------------------------------------------------------------

async function sendPasskeySignal(method, details) {
    if (!isPasskeySupported() || typeof PublicKeyCredential[method] !== 'function') {
        return false;
    }

    try {
        await PublicKeyCredential[method](details);
        return true;
    } catch (err) {
        return false;
    }
}

// The server does not recognize this passkey: it was deleted from the account.
function signalUnknownPasskey(rpId, credentialId) {
    return sendPasskeySignal('signalUnknownCredential', {
        rpId: rpId,
        credentialId: credentialId
    });
}

// The complete list of passkeys the server accepts for this user. The provider
// can remove or hide any other passkey it holds for the user.
function signalAcceptedPasskeys(rpId, userId, credentialIds) {
    return sendPasskeySignal('signalAllAcceptedCredentials', {
        rpId: rpId,
        userId: userId,
        allAcceptedCredentialIds: credentialIds || []
    });
}

// The user's current name, so the provider can update what it shows.
function signalPasskeyUserDetails(rpId, userId, name, displayName) {
    return sendPasskeySignal('signalCurrentUserDetails', {
        rpId: rpId,
        userId: userId,
        name: name,
        displayName: displayName || name
    });
}

if (typeof document !== 'undefined') {
    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', function () { enablePasskeyQuickSignIn(); });
    } else {
        enablePasskeyQuickSignIn();
    }
}
