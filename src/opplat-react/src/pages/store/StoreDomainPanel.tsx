import React, { useState } from 'react';
import { storeApi, storeErrorMessage } from '../../api/store.api';
import type { OnlineStoreOverview, StoreDomainOffer } from '../../types/store';
import { eur } from './StorePlanPanel';

interface Props {
  overview: OnlineStoreOverview;
  onReload: () => Promise<void>;
}

export const StoreDomainPanel: React.FC<Props> = ({ overview, onReload }) => {
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [ownedHost, setOwnedHost] = useState('');
  const [search, setSearch] = useState('');
  const [email, setEmail] = useState('');
  const [offers, setOffers] = useState<StoreDomainOffer[]>([]);

  const hasCustom = overview.domains.some((d) => d.mode !== 'OpplatSubdomain');

  const run = async (action: () => Promise<unknown>, failure: string) => {
    setBusy(true);
    setError(null);
    try {
      await action();
      await onReload();
    } catch (e) {
      setError(storeErrorMessage(e, failure));
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="flex flex-col gap-4">
      {error && <p role="alert" className="text-sm text-red-600 bg-red-50 rounded p-2">{error}</p>}

      <section className="card">
        <h3 className="font-semibold mb-2">Direcciones de la tienda</h3>
        <ul className="divide-y divide-gray-100 text-sm">
          {overview.domains.map((d) => (
            <li key={d.id} className="py-2 flex items-center justify-between gap-2">
              <span>
                {d.host}
                {d.isPrimary && <span className="ml-2 text-xs text-green-700">principal</span>}
              </span>
              <span className="text-xs text-gray-500">
                {d.status === 'Active' ? 'Activo' : d.status === 'PendingVerification' ? 'Pendiente de verificación' : d.status}
                {d.expiresAt && ` · caduca ${new Date(d.expiresAt).toLocaleDateString('es-ES')}`}
                {d.mode === 'CustomPurchased' && ` · renovación ${eur(d.clientYearlyPrice)}/año`}
              </span>
              {d.status === 'PendingVerification' && (
                <button className="btn-primary" disabled={busy} onClick={() => void run(() => storeApi.verifyDomain(d.id), 'No se pudo verificar el dominio')}>
                  Verificar
                </button>
              )}
            </li>
          ))}
        </ul>
        <p className="text-xs text-gray-500 mt-2">
          Un dominio propio añade {eur(overview.pricing.customDomainMonthlyFee)}/mes a la cuota de la tienda.
        </p>
      </section>

      {!hasCustom && (
        <>
          <section className="card">
            <h3 className="font-semibold mb-1">Ya tengo un dominio</h3>
            <p className="text-xs text-gray-500 mb-2">
              Gestiona tú el registro y el pago del dominio. Apunta un registro CNAME de tu dominio a{' '}
              <code>{overview.pricing.storefrontTargetHost}</code> y pulsa «Verificar».
            </p>
            <div className="flex gap-2">
              <input className="input-field" placeholder="www.mitienda.com" value={ownedHost} onChange={(e) => setOwnedHost(e.target.value)} />
              <button
                className="btn-primary"
                disabled={busy || !ownedHost}
                onClick={() => void run(async () => {
                  await storeApi.addOwnedDomain(ownedHost);
                  setOwnedHost('');
                }, 'No se pudo añadir el dominio')}
              >
                Añadir
              </button>
            </div>
          </section>

          <section className="card">
            <h3 className="font-semibold mb-1">Quiero que lo contratéis por mí</h3>
            <p className="text-xs text-gray-500 mb-2">
              Registramos el dominio, lo pagamos y te lo cobramos (coste del registrador + {overview.pricing.domainMarkupPercent}% +{' '}
              {eur(overview.pricing.domainHandlingFee)} de gestión, por año).
            </p>
            <div className="flex gap-2 mb-2">
              <input className="input-field" placeholder="mitienda" value={search} onChange={(e) => setSearch(e.target.value)} />
              <button
                className="btn-primary"
                disabled={busy || !search}
                onClick={() => void run(async () => setOffers(await storeApi.searchDomains(search)), 'No se pudo buscar el dominio')}
              >
                Buscar
              </button>
            </div>
            {offers.length > 0 && (
              <>
                <input
                  className="input-field mb-2"
                  type="email"
                  placeholder="Email del titular del dominio"
                  value={email}
                  onChange={(e) => setEmail(e.target.value)}
                />
                <ul className="divide-y divide-gray-100 text-sm">
                  {offers.map((o) => (
                    <li key={o.domain} className="py-2 flex items-center justify-between">
                      <span>{o.domain}</span>
                      <span className="text-gray-500">{o.available ? `${eur(o.clientYearlyPrice)}/año` : 'No disponible'}</span>
                      <button
                        className="btn-primary"
                        disabled={busy || !o.available || !email}
                        onClick={() => void run(async () => {
                          await storeApi.purchaseDomain(o.domain, email);
                          setOffers([]);
                        }, 'No se pudo contratar el dominio')}
                      >
                        Contratar
                      </button>
                    </li>
                  ))}
                </ul>
              </>
            )}
          </section>
        </>
      )}
    </div>
  );
};
