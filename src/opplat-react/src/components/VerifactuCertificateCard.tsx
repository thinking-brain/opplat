import React, { useEffect, useRef, useState } from 'react';
import { invoicesApi } from '../api/invoices.api';
import { VerifactuStatus } from '../types';
import { apiErrorMessage } from '../utils/businessProfile';

/** The AEAT certificate and submission status. Saves immediately, independently of any surrounding form. */
export const VerifactuCertificateCard: React.FC = () => {
  const [status, setStatus] = useState<VerifactuStatus | null>(null);
  const [file, setFile] = useState<File | null>(null);
  const [password, setPassword] = useState('');
  const [busy, setBusy] = useState(false);
  const [feedback, setFeedback] = useState<{ text: string; error: boolean } | null>(null);
  const fileInput = useRef<HTMLInputElement>(null);

  const load = async () => setStatus(await invoicesApi.getVerifactuStatus());

  useEffect(() => {
    load().catch(() => setFeedback({ text: 'No se pudo cargar el estado de VERI*FACTU', error: true }));
  }, []);

  const run = async (action: () => Promise<void>, success: string, fallback: string) => {
    setBusy(true);
    setFeedback(null);
    try {
      await action();
      await load();
      setFeedback({ text: success, error: false });
    } catch (err) {
      setFeedback({ text: apiErrorMessage(err, fallback), error: true });
    } finally {
      setBusy(false);
    }
  };

  const handleUpload = () => {
    if (!file) return;
    void run(async () => {
      await invoicesApi.uploadCertificate(file, password);
      setFile(null);
      setPassword('');
      if (fileInput.current) fileInput.current.value = '';
    }, 'Certificado guardado', 'No se pudo guardar el certificado');
  };

  const handleRemove = () => {
    if (!window.confirm('¿Quitar el certificado? Las facturas dejarán de enviarse a la AEAT.')) return;
    void run(async () => { await invoicesApi.deleteCertificate(); }, 'Certificado eliminado', 'No se pudo quitar el certificado');
  };

  const certificate = status?.certificate;
  const expired = certificate ? new Date(certificate.expiresAtUtc) <= new Date() : false;

  return (
    <div className="card p-4 space-y-3">
      <h2 className="font-semibold text-gray-700">Envío a la AEAT</h2>

      {status && !status.system.submissionEnabled && (
        <p className="text-sm text-yellow-800 bg-yellow-50 border border-yellow-200 rounded p-2">
          El envío a la AEAT no está activado en este servidor. Las facturas quedan pendientes.
        </p>
      )}
      {status?.system.submissionEnabled && status.system.environment === 'Test' && (
        <p className="text-sm text-blue-800 bg-blue-50 border border-blue-200 rounded p-2">
          Entorno de pruebas de la AEAT: los envíos no tienen validez fiscal.
        </p>
      )}

      {certificate ? (
        <div className="text-sm bg-gray-50 rounded p-2 space-y-0.5">
          <p className="break-all">{certificate.subject}</p>
          <p className={expired ? 'text-red-600 font-medium' : 'text-gray-500'}>
            {expired ? 'Caducado el' : 'Válido hasta'} {new Date(certificate.expiresAtUtc).toLocaleDateString('es-ES')}
          </p>
          <button type="button" onClick={handleRemove} disabled={busy} className="text-red-600 hover:underline">
            Quitar certificado
          </button>
        </div>
      ) : status && (
        <p className="text-sm text-gray-500">Sube el certificado digital del negocio para enviar las facturas.</p>
      )}

      <div className="grid grid-cols-2 gap-3">
        <label className="block text-sm font-medium text-gray-700">
          Certificado (.pfx o .p12)
          <input
            ref={fileInput}
            type="file"
            accept=".pfx,.p12,application/x-pkcs12"
            disabled={busy}
            onChange={e => setFile(e.target.files?.[0] ?? null)}
            className="block text-sm mt-1"
          />
        </label>
        <label className="block text-sm font-medium text-gray-700">
          Contraseña del certificado
          <input
            type="password"
            autoComplete="new-password"
            className="input-field mt-1"
            value={password}
            disabled={busy}
            onChange={e => setPassword(e.target.value)}
          />
        </label>
      </div>
      <button type="button" className="btn-secondary text-sm" onClick={handleUpload} disabled={busy || !file}>
        {certificate ? 'Sustituir certificado' : 'Subir certificado'}
      </button>
      {feedback && (
        <p role="status" className={`text-sm ${feedback.error ? 'text-red-700' : 'text-green-700'}`}>{feedback.text}</p>
      )}

      {status && (
        <p className="text-xs text-gray-400">
          Pendientes: {status.pendingCount} · Rechazadas: {status.rejectedCount} · {status.system.softwareName} {status.system.softwareVersion}
          {status.system.producerName && ` · Productor: ${status.system.producerName} (${status.system.producerTaxId})`}
        </p>
      )}
    </div>
  );
};
