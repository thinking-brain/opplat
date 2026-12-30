export interface StorefrontContext {
  /** Host to resolve to a tenant; null when the tenant is already in the URL path. */
  host: string | null;
  tenant: string | null;
  basePath: string;
}

const hostSuffixes = (import.meta.env.VITE_STOREFRONT_HOST_SUFFIXES ?? '.shop.opplat.local,.shop.opplat.com')
  .split(',')
  .map((s) => s.trim().toLowerCase())
  .filter(Boolean);

/** Returns the storefront context for this URL, or null when the admin app should load. */
export function detectStorefront(): StorefrontContext | null {
  const host = window.location.hostname.toLowerCase();
  const pathMatch = /^\/shop\/([a-z0-9-]+)(\/|$)/i.exec(window.location.pathname);
  if (pathMatch) {
    // Development fallback that needs no DNS: http://localhost:3200/shop/<tenant>
    return { host: null, tenant: pathMatch[1].toLowerCase(), basePath: `/shop/${pathMatch[1]}` };
  }

  const isStoreHost = import.meta.env.VITE_STOREFRONT_ONLY === 'true'
    || hostSuffixes.some((suffix) => host.endsWith(suffix));
  return isStoreHost ? { host, tenant: null, basePath: '/' } : null;
}
