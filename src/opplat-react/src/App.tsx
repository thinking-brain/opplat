import { Navigate, Route, Routes } from 'react-router-dom';
import { AuthCallbackPage } from './auth/AuthCallbackPage';
import { Layout } from './components/Layout';
import { ProtectedRoute } from './auth/ProtectedRoute';
import { TenantAccessGate } from './auth/TenantAccessGate';
import { HomePage } from './pages/HomePage';
import { InventoryPage } from './pages/InventoryPage';
import { InvoicesPage } from './pages/InvoicesPage';
import { InvoiceSettingsPage } from './pages/InvoiceSettingsPage';
import { OnboardingPage } from './pages/OnboardingPage';
import { LoginPage } from './pages/LoginPage';
import { RegisterPage } from './pages/RegisterPage';
import { CardSetupCallbackPage } from './pages/CardSetupCallbackPage';
import { ProductsPage } from './pages/ProductsPage';
import { ProductClassificationsPage } from './pages/ProductClassificationsPage';
import { ProductGroupsPage } from './pages/ProductGroupsPage';
import { SellPage } from './pages/SellPage';
import { PosPage } from './pages/PosPage';
import { PosSettingsPage } from './pages/PosSettingsPage';
import { UsersPage } from './pages/UsersPage';
import { WarehousesPage } from './pages/WarehousesPage';
import { BillingPage } from './pages/BillingPage';
import { OnlineStorePage } from './pages/OnlineStorePage';
import { PaymentMethodsPage } from './pages/PaymentMethodsPage';
import { SubscriptionChangePage } from './pages/SubscriptionChangePage';
import { SecurityPage } from './pages/SecurityPage';
import { UserDataPage } from './pages/UserDataPage';
import { appConfig } from './runtimeConfig';

function App() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route path="/register" element={<RegisterPage />} />
      <Route path="/billing/card-setup/callback" element={<CardSetupCallbackPage />} />
      <Route path="/auth/callback" element={<AuthCallbackPage title="Completando inicio de sesión" />} />
      <Route path="/auth/silent-renew" element={<AuthCallbackPage title="Renovando sesión" />} />
      <Route
        path="/"
        element={
          <ProtectedRoute>
            <TenantAccessGate>
              <Layout />
            </TenantAccessGate>
          </ProtectedRoute>
        }
      >
        <Route index element={<HomePage />} />
        <Route path="products" element={<ProductsPage />} />
        <Route path="sell" element={<SellPage />} />
        <Route path="pos" element={<PosPage />} />
        <Route
          path="pos/settings"
          element={(
            <ProtectedRoute
              requiredRoles={appConfig.accessControl.tenantUserManagementRoles}
              unauthorizedTitle="Sección reservada para TenantAdmin"
              unauthorizedMessage="Solo un TenantAdmin puede configurar cajas y datáfonos."
            >
              <PosSettingsPage />
            </ProtectedRoute>
          )}
        />
        <Route
          path="users"
          element={(
            <ProtectedRoute
              requiredRoles={appConfig.accessControl.tenantUserManagementRoles}
              unauthorizedTitle="Sección reservada para TenantAdmin"
              unauthorizedMessage="Solo un TenantAdmin puede administrar usuarios y permisos del tenant desde esta app."
            >
              <UsersPage />
            </ProtectedRoute>
          )}
        />
        <Route path="inventory" element={<InventoryPage />} />
        <Route path="inventory/warehouses" element={<WarehousesPage />} />
        <Route path="inventory/classifications" element={<ProductClassificationsPage />} />
        <Route path="inventory/groups" element={<ProductGroupsPage />} />
        <Route path="invoices" element={<InvoicesPage />} />
        <Route
          path="onboarding"
          element={(
            <ProtectedRoute
              requiredRoles={appConfig.accessControl.tenantUserManagementRoles}
              unauthorizedTitle="Sección reservada para TenantAdmin"
              unauthorizedMessage="Solo un TenantAdmin puede configurar los datos del negocio."
            >
              <OnboardingPage />
            </ProtectedRoute>
          )}
        />
        <Route
          path="invoicing/settings"
          element={(
            <ProtectedRoute
              requiredRoles={appConfig.accessControl.tenantUserManagementRoles}
              unauthorizedTitle="Sección reservada para TenantAdmin"
              unauthorizedMessage="Solo un TenantAdmin puede gestionar los datos legales de la empresa."
            >
              <InvoiceSettingsPage />
            </ProtectedRoute>
          )}
        />
        <Route path="account/security" element={<SecurityPage />} />
        <Route
          path="store"
          element={(
            <ProtectedRoute
              requiredRoles={appConfig.accessControl.tenantUserManagementRoles}
              unauthorizedTitle="Sección reservada para TenantAdmin"
              unauthorizedMessage="Solo un TenantAdmin puede gestionar la tienda online."
            >
              <OnlineStorePage />
            </ProtectedRoute>
          )}
        />
        <Route path="account/profile" element={<UserDataPage />} />
        <Route
          path="billing"
          element={(
            <ProtectedRoute
              requiredRoles={appConfig.accessControl.tenantUserManagementRoles}
              unauthorizedTitle="Sección reservada para TenantAdmin"
              unauthorizedMessage="Solo un TenantAdmin puede gestionar la facturación de este tenant desde esta app."
            >
              <BillingPage />
            </ProtectedRoute>
          )}
        />
        <Route
          path="billing/payment-methods"
          element={(
            <ProtectedRoute
              requiredRoles={appConfig.accessControl.tenantUserManagementRoles}
              unauthorizedTitle="Sección reservada para TenantAdmin"
              unauthorizedMessage="Solo un TenantAdmin puede gestionar la facturación de este tenant desde esta app."
            >
              <PaymentMethodsPage />
            </ProtectedRoute>
          )}
        />
        <Route
          path="billing/subscription"
          element={(
            <ProtectedRoute
              requiredRoles={appConfig.accessControl.tenantUserManagementRoles}
              unauthorizedTitle="Sección reservada para TenantAdmin"
              unauthorizedMessage="Solo un TenantAdmin puede gestionar la facturación de este tenant desde esta app."
            >
              <SubscriptionChangePage />
            </ProtectedRoute>
          )}
        />
      </Route>
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  );
}

export default App;
