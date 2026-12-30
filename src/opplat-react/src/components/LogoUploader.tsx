import React, { useEffect, useState } from 'react';
import { invoicesApi } from '../api/invoices.api';
import { apiErrorMessage } from '../utils/businessProfile';

const MAX_LOGO_BYTES = 1024 * 1024;

/** Uploads and removes the business logo immediately, independently of any surrounding form. */
export const LogoUploader: React.FC = () => {
  const [logo, setLogo] = useState<Blob | null>(null);
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');

  useEffect(() => {
    invoicesApi.getLogo()
      .then(setLogo)
      .catch(() => setError('No se pudo cargar el logo'));
  }, []);

  useEffect(() => {
    if (!logo) {
      setPreviewUrl(null);
      return;
    }

    const url = URL.createObjectURL(logo);
    setPreviewUrl(url);
    return () => URL.revokeObjectURL(url);
  }, [logo]);

  const run = async (action: () => Promise<void>, fallback: string) => {
    setBusy(true);
    setError('');
    try {
      await action();
    } catch (err) {
      setError(apiErrorMessage(err, fallback));
    } finally {
      setBusy(false);
    }
  };

  const handleFile = (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;
    if (file.size > MAX_LOGO_BYTES) {
      setError('El logo debe pesar 1 MB como máximo');
      return;
    }

    void run(async () => {
      await invoicesApi.uploadLogo(file);
      setLogo(file);
    }, 'No se pudo subir el logo');
  };

  const handleRemove = () => run(async () => {
    await invoicesApi.deleteLogo();
    setLogo(null);
  }, 'No se pudo quitar el logo');

  return (
    <div>
      <label className="block text-sm font-medium text-gray-700 mb-1" htmlFor="business-logo">
        Logo (PNG o JPEG, máx. 1 MB)
      </label>
      {previewUrl && (
        <img src={previewUrl} alt="Logo del negocio" className="mb-2 max-h-20 max-w-60 border border-gray-200 rounded p-1" />
      )}
      <input
        id="business-logo"
        type="file"
        accept="image/png,image/jpeg"
        disabled={busy}
        onChange={handleFile}
        className="block text-sm"
      />
      {previewUrl && (
        <button type="button" onClick={handleRemove} disabled={busy} className="mt-2 text-sm text-red-600 hover:underline">
          Quitar logo
        </button>
      )}
      {error && <p className="mt-1 text-sm text-red-700">{error}</p>}
    </div>
  );
};
