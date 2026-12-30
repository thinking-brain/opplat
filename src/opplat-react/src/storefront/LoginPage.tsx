import React, { useEffect, useRef, useState } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import { SocialProvider, storefrontApi } from './storefront.api';
import { useSession } from './session';

declare global {
  interface Window {
    google?: {
      accounts: {
        id: {
          initialize: (options: Record<string, unknown>) => void;
          renderButton: (element: HTMLElement, options: Record<string, unknown>) => void;
        };
      };
    };
  }
}

const nonceKey = 'shopLoginNonce';
const returnKey = 'shopLoginReturn';

const randomNonce = () => {
  const bytes = new Uint8Array(16);
  crypto.getRandomValues(bytes);
  return Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
};

const loadScript = (src: string) => new Promise<void>((resolve, reject) => {
  if (document.querySelector(`script[src="${src}"]`)) return resolve();
  const script = document.createElement('script');
  script.src = src;
  script.async = true;
  script.onload = () => resolve();
  script.onerror = () => reject(new Error('No se pudo cargar el inicio de sesión'));
  document.head.appendChild(script);
});

const GoogleButton: React.FC<{ clientId: string; onToken: (idToken: string, nonce: string) => void }> = ({ clientId, onToken }) => {
  const container = useRef<HTMLDivElement>(null);
  const latest = useRef(onToken);
  latest.current = onToken;
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    const nonce = randomNonce();
    loadScript('https://accounts.google.com/gsi/client')
      .then(() => {
        if (cancelled || !container.current || !window.google) return;
        window.google.accounts.id.initialize({
          client_id: clientId,
          nonce,
          callback: (response: { credential: string }) => latest.current(response.credential, nonce),
        });
        window.google.accounts.id.renderButton(container.current, { theme: 'outline', size: 'large', text: 'signin_with', width: 280 });
      })
      .catch((e: Error) => !cancelled && setError(e.message));
    return () => { cancelled = true; };
  }, [clientId]);

  return error ? <p className="text-sm text-red-600">{error}</p> : <div ref={container} />;
};

const startMicrosoft = (clientId: string, callbackPath: string, returnTo: string) => {
  const nonce = randomNonce();
  sessionStorage.setItem(nonceKey, nonce);
  sessionStorage.setItem(returnKey, returnTo);
  const params = new URLSearchParams({
    client_id: clientId,
    response_type: 'id_token',
    redirect_uri: `${window.location.origin}${callbackPath}`,
    scope: 'openid profile email',
    response_mode: 'fragment',
    nonce,
  });
  window.location.assign(`https://login.microsoftonline.com/common/oauth2/v2.0/authorize?${params.toString()}`);
};

/** Sign-in page: social providers, plus an email-only sign-in when the platform enables it for development. */
export const LoginPage: React.FC<{ tenant: string; basePath: string }> = ({ tenant, basePath }) => {
  const { signIn, customer } = useSession();
  const navigate = useNavigate();
  const location = useLocation();
  const returnTo = (location.state as { from?: string } | null)?.from ?? '/account';
  const [providers, setProviders] = useState<SocialProvider[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [devEmail, setDevEmail] = useState('');
  const callbackPath = `${basePath === '/' ? '' : basePath}/login/callback`;

  useEffect(() => {
    storefrontApi.providers(tenant).then(setProviders).catch((e: Error) => setError(e.message));
  }, [tenant]);

  useEffect(() => {
    if (customer) navigate(returnTo, { replace: true });
  }, [customer, navigate, returnTo]);

  const complete = async (provider: string, idToken: string, nonce?: string) => {
    setError(null);
    try {
      await signIn(provider, idToken, nonce);
    } catch (e) {
      setError(e instanceof Error ? e.message : 'No se pudo iniciar sesión');
    }
  };

  const google = providers?.find((p) => p.provider.toLowerCase() === 'google');
  const microsoft = providers?.find((p) => p.provider.toLowerCase() === 'microsoft');
  const dev = providers?.find((p) => p.provider === 'dev');
  const supported = [google, microsoft, dev].filter(Boolean);

  return (
    <div className="max-w-sm mx-auto mt-8 flex flex-col gap-4">
      <h1 className="text-xl font-bold">Iniciar sesión</h1>
      <p className="text-sm text-gray-600">Guarda tus direcciones, datos de facturación y tarjetas para comprar más rápido.</p>
      {error && <p role="alert" className="text-sm text-red-600 bg-red-50 rounded p-2">{error}</p>}
      {providers === null && !error && <p className="text-sm text-gray-500">Cargando...</p>}
      {providers !== null && supported.length === 0 && (
        <p className="text-sm text-amber-800 bg-amber-50 rounded p-3">
          Esta tienda todavía no tiene métodos de inicio de sesión configurados. Puedes comprar como invitado.
        </p>
      )}
      {google && <GoogleButton clientId={google.clientId} onToken={(idToken, nonce) => void complete(google.provider, idToken, nonce)} />}
      {microsoft && (
        <button
          className="border border-gray-300 rounded px-4 py-2 text-sm font-medium hover:bg-gray-50"
          onClick={() => startMicrosoft(microsoft.clientId, callbackPath, returnTo)}
        >
          Continuar con Microsoft
        </button>
      )}
      {dev && (
        <form
          className="flex flex-col gap-2 border border-dashed border-gray-300 rounded p-3"
          onSubmit={(e) => { e.preventDefault(); void complete(dev.provider, devEmail.trim()); }}
        >
          <p className="text-xs text-gray-500">Inicio de sesión de desarrollo: entra con cualquier email, sin contraseña.</p>
          <input className="w-full border border-gray-300 rounded px-3 py-2" type="email" required placeholder="tu@email.com" value={devEmail} onChange={(e) => setDevEmail(e.target.value)} />
          <button className="bg-gray-900 text-white rounded px-4 py-2">Entrar</button>
        </form>
      )}
    </div>
  );
};

/** Landing page of the Microsoft redirect: reads the ID token from the URL fragment and signs in. */
export const LoginCallback: React.FC = () => {
  const { signIn } = useSession();
  const navigate = useNavigate();
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    const params = new URLSearchParams(window.location.hash.replace(/^#/, ''));
    const idToken = params.get('id_token');
    const nonce = sessionStorage.getItem(nonceKey) ?? undefined;
    const returnTo = sessionStorage.getItem(returnKey) ?? '/account';
    sessionStorage.removeItem(nonceKey);
    sessionStorage.removeItem(returnKey);
    if (!idToken) {
      setError(params.get('error_description') ?? 'No se recibió el inicio de sesión.');
      return;
    }

    window.history.replaceState(null, '', window.location.pathname);
    signIn('microsoft', idToken, nonce)
      .then(() => navigate(returnTo, { replace: true }))
      .catch((e: Error) => setError(e.message));
    // Runs once on arrival.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  return error
    ? <p role="alert" className="max-w-xl mx-auto mt-16 p-6 rounded-lg text-center bg-red-50 text-red-700">{error}</p>
    : <p className="max-w-xl mx-auto mt-16 p-6 text-center text-gray-600">Iniciando sesión...</p>;
};
