import React, { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react';
import { ApiError, Customer, storefrontApi } from './storefront.api';

interface SessionState {
  customer: Customer | null;
  /** Storefront token of the signed-in shopper, null for guests. */
  token: string | null;
  loading: boolean;
  signIn: (provider: string, idToken: string, nonce?: string) => Promise<void>;
  signOut: () => void;
  setCustomer: (customer: Customer) => void;
  refresh: () => Promise<void>;
}

const SessionContext = createContext<SessionState | null>(null);

export const useSession = (): SessionState => {
  const value = useContext(SessionContext);
  if (!value) throw new Error('Storefront session missing');
  return value;
};

const storageKey = (tenant: string) => `shopToken:${tenant}`;

export const SessionProvider: React.FC<{ tenant: string; children: React.ReactNode }> = ({ tenant, children }) => {
  const [token, setToken] = useState<string | null>(() => localStorage.getItem(storageKey(tenant)));
  const [customer, setCustomer] = useState<Customer | null>(null);
  const [loading, setLoading] = useState<boolean>(() => localStorage.getItem(storageKey(tenant)) !== null);

  const signOut = useCallback(() => {
    localStorage.removeItem(storageKey(tenant));
    setToken(null);
    setCustomer(null);
  }, [tenant]);

  const load = useCallback(async (current: string) => {
    try {
      setCustomer(await storefrontApi.me(tenant, current));
    } catch (e) {
      // An expired or revoked token (or a deleted account) simply turns the shopper into a guest.
      if (e instanceof ApiError && (e.status === 401 || e.status === 403)) signOut();
    } finally {
      setLoading(false);
    }
  }, [tenant, signOut]);

  useEffect(() => {
    if (token) void load(token);
    else setLoading(false);
    // The token only changes through signIn/signOut, which already keep the customer in sync.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [tenant]);

  const signIn = useCallback(async (provider: string, idToken: string, nonce?: string) => {
    const session = await storefrontApi.signIn(tenant, provider, idToken, nonce);
    localStorage.setItem(storageKey(tenant), session.accessToken);
    setToken(session.accessToken);
    setCustomer(session.customer);
  }, [tenant]);

  const value = useMemo<SessionState>(() => ({
    customer,
    token,
    loading,
    signIn,
    signOut,
    setCustomer,
    refresh: async () => { if (token) await load(token); },
  }), [customer, token, loading, signIn, signOut, load]);

  return <SessionContext.Provider value={value}>{children}</SessionContext.Provider>;
};
