import React, { useEffect, useState } from 'react';
import axios from 'axios';
import {
  Alert,
  Button,
  Card,
  CardContent,
  CircularProgress,
  Stack,
  TextField,
} from '@mui/material';
import { adminApi } from '../api/admin.api';
import { PageHeader } from '../components/PageHeader';
import type { PlatformFiscalSettings } from '../types';

type TextKey = 'companyName' | 'taxId' | 'address' | 'country' | 'email' | 'phone' | 'website';

const fields: { key: TextKey; label: string; required?: boolean; type?: string; maxLength: number }[] = [
  { key: 'companyName', label: 'Razón social', required: true, maxLength: 200 },
  { key: 'taxId', label: 'NIF / VAT ID', required: true, maxLength: 20 },
  { key: 'address', label: 'Domicilio fiscal', required: true, maxLength: 300 },
  { key: 'country', label: 'País', maxLength: 60 },
  { key: 'email', label: 'Email de facturación', type: 'email', maxLength: 256 },
  { key: 'phone', label: 'Teléfono', maxLength: 40 },
  { key: 'website', label: 'Web', maxLength: 256 },
];

const errorMessage = (error: unknown, fallback: string): string =>
  (axios.isAxiosError<{ message?: string }>(error) && error.response?.data?.message) || fallback;

export const FiscalDataPage: React.FC = () => {
  const [form, setForm] = useState<PlatformFiscalSettings | null>(null);
  const [vatRate, setVatRate] = useState('');
  const [saving, setSaving] = useState(false);
  const [feedback, setFeedback] = useState<{ severity: 'success' | 'error'; message: string } | null>(null);

  const show = (settings: PlatformFiscalSettings) => {
    setForm(settings);
    setVatRate(String(settings.vatRate));
  };

  useEffect(() => {
    adminApi.getFiscalSettings()
      .then(show)
      .catch(error => setFeedback({ severity: 'error', message: errorMessage(error, 'No se pudieron cargar los datos fiscales') }));
  }, []);

  const handleSubmit = async (event: React.FormEvent) => {
    event.preventDefault();
    if (!form) return;
    setSaving(true);
    setFeedback(null);
    try {
      show(await adminApi.saveFiscalSettings({ ...form, vatRate: Number(vatRate) }));
      setFeedback({ severity: 'success', message: 'Datos fiscales guardados' });
    } catch (error) {
      setFeedback({ severity: 'error', message: errorMessage(error, 'No se pudieron guardar los datos fiscales') });
    } finally {
      setSaving(false);
    }
  };

  return (
    <Stack spacing={3} maxWidth={720}>
      <PageHeader
        title="Datos fiscales de Opplat"
        subtitle="Se imprimen como emisor en las facturas de suscripción de todos los clientes."
      />
      {feedback && <Alert severity={feedback.severity}>{feedback.message}</Alert>}
      {form && !form.isSaved && (
        <Alert severity="warning">
          Todavía no has guardado los datos. Las facturas no son válidas sin razón social, NIF y domicilio.
        </Alert>
      )}
      {!form ? (
        !feedback && <CircularProgress />
      ) : (
        <Card variant="outlined">
          <CardContent>
            <Stack component="form" spacing={2} onSubmit={handleSubmit}>
              {fields.map(field => (
                <TextField
                  key={field.key}
                  label={field.label}
                  required={field.required}
                  type={field.type}
                  inputProps={{ maxLength: field.maxLength }}
                  value={form[field.key] ?? ''}
                  onChange={event => setForm({ ...form, [field.key]: event.target.value })}
                />
              ))}
              <TextField
                label="IVA incluido en los precios (%)"
                required
                type="number"
                inputProps={{ min: 0, max: 99.99, step: 0.01 }}
                helperText="Se desglosa para clientes en España. No cambia el importe cobrado."
                value={vatRate}
                onChange={event => setVatRate(event.target.value)}
              />
              <Button type="submit" variant="contained" disabled={saving}>
                {saving ? 'Guardando...' : 'Guardar'}
              </Button>
            </Stack>
          </CardContent>
        </Card>
      )}
    </Stack>
  );
};
