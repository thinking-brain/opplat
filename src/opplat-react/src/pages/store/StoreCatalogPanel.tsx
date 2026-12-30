import React, { useCallback, useEffect, useState } from 'react';
import { storeApi, storeErrorMessage } from '../../api/store.api';
import { LoadingSpinner } from '../../components/LoadingSpinner';
import type { StoreCatalogItem } from '../../types/store';
import { eur } from './StorePlanPanel';

const ACCEPTED_IMAGES = 'image/jpeg,image/png,image/webp';

export const StoreCatalogPanel: React.FC = () => {
  const [items, setItems] = useState<StoreCatalogItem[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setItems(await storeApi.catalog());
  }, []);

  useEffect(() => {
    load()
      .catch((e) => setError(storeErrorMessage(e, 'No se pudo cargar el catálogo')))
      .finally(() => setLoading(false));
  }, [load]);

  const run = async (action: () => Promise<unknown>, failure: string) => {
    setError(null);
    try {
      await action();
      await load();
    } catch (e) {
      setError(storeErrorMessage(e, failure));
    }
  };

  const togglePublished = (item: StoreCatalogItem) =>
    run(
      () =>
        storeApi.saveProduct(item.productForSaleId, {
          published: !item.published,
          title: item.title,
          publicDescription: item.publicDescription,
          sortOrder: item.sortOrder,
          maxPerOrder: item.maxPerOrder,
        }),
      'No se pudo actualizar el producto',
    );

  if (loading) return <LoadingSpinner />;

  return (
    <div className="flex flex-col gap-3">
      <p className="text-xs text-gray-500">
        Elige qué productos se venden online. Cada producto necesita al menos una imagen para publicarse y solo se puede comprar si hay stock.
      </p>
      {error && <p role="alert" className="text-sm text-red-600 bg-red-50 rounded p-2">{error}</p>}
      {items.map((item) => (
        <div key={item.productForSaleId} className="card flex flex-col gap-2">
          <div className="flex items-center justify-between gap-2">
            <div>
              <span className="font-semibold">{item.name}</span>
              <span className="ml-2 text-sm text-gray-500">{eur(item.price)}</span>
              <p className="text-xs text-gray-500">
                {item.stockTracked ? `Stock disponible: ${item.availableStock ?? 0}` : 'Sin control de stock (siempre disponible)'}
              </p>
            </div>
            <label className="flex items-center gap-2 text-sm">
              <input type="checkbox" checked={item.published} onChange={() => void togglePublished(item)} />
              Publicado
            </label>
          </div>
          <div className="flex flex-wrap gap-2 items-center">
            {item.images.map((image) => (
              <div key={image.id} className="relative">
                <img src={image.url} alt={image.altText ?? item.name} className="h-16 w-16 object-cover rounded border" />
                <button
                  className="absolute -top-1 -right-1 bg-white rounded-full text-xs text-red-600 border px-1"
                  aria-label="Eliminar imagen"
                  onClick={() => void run(() => storeApi.deleteImage(image.id), 'No se pudo eliminar la imagen')}
                >
                  ×
                </button>
              </div>
            ))}
            <label className="text-sm text-blue-600 cursor-pointer">
              + Añadir imagen
              <input
                type="file"
                accept={ACCEPTED_IMAGES}
                className="hidden"
                onChange={(e) => {
                  const file = e.target.files?.[0];
                  e.target.value = '';
                  if (file) void run(() => storeApi.uploadImage(item.productForSaleId, file, item.name), 'No se pudo subir la imagen');
                }}
              />
            </label>
          </div>
        </div>
      ))}
      {items.length === 0 && <p className="text-sm text-gray-500">No hay productos de venta activos.</p>}
    </div>
  );
};
