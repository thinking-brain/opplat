import React, { useCallback, useEffect, useState } from 'react';
import { storeApi, storeErrorMessage } from '../api/store.api';
import { LoadingSpinner } from '../components/LoadingSpinner';
import type { OnlineStoreOverview } from '../types/store';
import { StoreCatalogPanel } from './store/StoreCatalogPanel';
import { StoreDomainPanel } from './store/StoreDomainPanel';
import { StoreOrdersPanel } from './store/StoreOrdersPanel';
import { StorePlanPanel } from './store/StorePlanPanel';
import { StoreSettingsPanel } from './store/StoreSettingsPanel';

type Tab = 'plan' | 'domain' | 'settings' | 'products' | 'orders';

const tabs: { id: Tab; label: string; needsActiveStore: boolean }[] = [
  { id: 'plan', label: 'Plan y cargos', needsActiveStore: false },
  { id: 'domain', label: 'Dominio', needsActiveStore: true },
  { id: 'settings', label: 'Ajustes', needsActiveStore: true },
  { id: 'products', label: 'Productos', needsActiveStore: true },
  { id: 'orders', label: 'Pedidos', needsActiveStore: true },
];

export const OnlineStorePage: React.FC = () => {
  const [overview, setOverview] = useState<OnlineStoreOverview | null>(null);
  const [tab, setTab] = useState<Tab>('plan');
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setOverview(await storeApi.overview());
  }, []);

  useEffect(() => {
    load().catch((e) => setError(storeErrorMessage(e, 'No se pudo cargar la tienda online')));
  }, [load]);

  if (error) return <p role="alert" className="text-sm text-red-600 bg-red-50 rounded p-2">{error}</p>;
  if (!overview) return <LoadingSpinner />;

  const storeActive = overview.enabled && overview.status === 'Active';
  const visibleTabs = tabs.filter((t) => !t.needsActiveStore || storeActive);
  const current = visibleTabs.some((t) => t.id === tab) ? tab : 'plan';

  return (
    <div className="flex flex-col gap-4 max-w-4xl">
      <div>
        <h1 className="text-2xl font-bold">Tienda online</h1>
        <p className="text-sm text-gray-600">
          Vende tus productos online con el stock de tu inventario. El coste depende del plan de tráfico y del dominio.
        </p>
      </div>

      <div className="flex gap-4 border-b border-gray-200">
        {visibleTabs.map((t) => (
          <button
            key={t.id}
            className={`pb-2 text-sm ${current === t.id ? 'border-b-2 border-blue-600 font-semibold' : 'text-gray-600'}`}
            onClick={() => setTab(t.id)}
          >
            {t.label}
          </button>
        ))}
      </div>

      {current === 'plan' && <StorePlanPanel overview={overview} onChange={setOverview} />}
      {current === 'domain' && <StoreDomainPanel overview={overview} onReload={load} />}
      {current === 'settings' && <StoreSettingsPanel />}
      {current === 'products' && <StoreCatalogPanel />}
      {current === 'orders' && <StoreOrdersPanel />}
    </div>
  );
};
