import React from 'react';
import ReactDOM from 'react-dom/client';
import { BrowserRouter } from 'react-router-dom';
import './index.css';
import App from './App';
import { AuthProvider } from './auth/AuthContext';
import { detectStorefront } from './storefront/context';
import { StorefrontApp } from './storefront/StorefrontApp';

const storefront = detectStorefront();

ReactDOM.createRoot(document.getElementById('root')!).render(
  <React.StrictMode>
    {storefront ? (
      // The storefront is anonymous, so it skips the auth provider entirely.
      <BrowserRouter basename={storefront.basePath}>
        <StorefrontApp context={storefront} />
      </BrowserRouter>
    ) : (
      <BrowserRouter>
        <AuthProvider>
          <App />
        </AuthProvider>
      </BrowserRouter>
    )}
  </React.StrictMode>
);
