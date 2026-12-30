import axios, { AxiosHeaders, type AxiosInstance, type InternalAxiosRequestConfig } from 'axios';
import { getStoredTenantIdentifier, getTenantIdentifierFromUser, persistTenantIdentifier } from '../auth/claims';
import { getOidcUser, removeOidcUser } from '../auth/oidc';
import { appConfig } from '../runtimeConfig';

const setHeader = (
  config: InternalAxiosRequestConfig,
  headerName: string,
  value: string,
): void => {
  if (!config.headers) {
    config.headers = new AxiosHeaders();
  }

  config.headers.set(headerName, value);
};

const createAxiosClient = (baseURL: string, _tenantScoped = true): AxiosInstance => {
  const client = axios.create({
    baseURL,
    headers: {
      'Content-Type': 'application/json',
    },
  });

  client.interceptors.request.use(
    async (config: InternalAxiosRequestConfig) => {
      // With the JSON default, axios would serialize FormData to JSON; unset it so the browser adds the multipart boundary.
      if (config.data instanceof FormData) {
        config.headers?.delete('Content-Type');
      }

      const oidcUser = await getOidcUser();
      const accessToken = oidcUser?.access_token;
      if (accessToken) {
        setHeader(config, 'Authorization', `Bearer ${accessToken}`);
      }

      const tenantIdentifier = getStoredTenantIdentifier() ?? getTenantIdentifierFromUser(oidcUser);
      if (tenantIdentifier) {
        persistTenantIdentifier(tenantIdentifier);
        setHeader(config, 'X-Tenant-Identifier', tenantIdentifier);
      }

      return config;
    },
    (error) => Promise.reject(error)
  );

  client.interceptors.response.use(
    (response) => response,
    async (error) => {
      if (error.response?.status === 401) {
        await removeOidcUser();
        persistTenantIdentifier(null);
        if (!window.location.pathname.startsWith('/login')) {
          window.location.assign(appConfig.authLogoutRedirectPath);
        }
      }
      return Promise.reject(error);
    }
  );

  return client;
};

export const authAxiosClient = createAxiosClient(appConfig.authApiUrl, true);

export const salesAxiosClient = createAxiosClient(appConfig.salesApiUrl, true);

export const inventoryAxiosClient = createAxiosClient(appConfig.inventoryApiUrl, true);

// Plain client for public endpoints (no auth token, no tenant scoping)
export const adminPublicAxiosClient = axios.create({
  baseURL: appConfig.adminApiUrl,
  headers: { 'Content-Type': 'application/json' },
});

export default authAxiosClient;
