/// <reference types="vitest/config" />
import { defineConfig } from "vitest/config";
import react from "@vitejs/plugin-react";

// La SPA se sirve bajo /app por el propio host .NET (wwwroot/app), conviviendo con la interfaz
// clásica en la raíz durante la transición. En desarrollo, /api y /auth se redirigen al backend.
export default defineConfig({
  plugins: [react()],
  base: "/app/",
  build: {
    outDir: "../src/AlxorCore.Api/wwwroot/app",
    emptyOutDir: true,
    sourcemap: false,
  },
  server: {
    proxy: {
      "/api": "http://localhost:5080",
      "/auth": "http://localhost:5080",
      "/empresas": "http://localhost:5080",
      "/facturas": "http://localhost:5080",
      "/presupuestos": "http://localhost:5080",
      "/pedidos-venta": "http://localhost:5080",
      "/gastos": "http://localhost:5080",
      "/recepcion": "http://localhost:5080",
      "/tesoreria": "http://localhost:5080",
      "/cobros": "http://localhost:5080",
      "/pagos": "http://localhost:5080",
      "/financiacion": "http://localhost:5080",
      "/inventario": "http://localhost:5080",
      "/compras": "http://localhost:5080",
      "/proyectos": "http://localhost:5080",
      "/produccion": "http://localhost:5080",
      "/personal": "http://localhost:5080",
      "/aprobaciones": "http://localhost:5080",
      "/analitica": "http://localhost:5080",
      "/informes": "http://localhost:5080",
      "/contabilidad": "http://localhost:5080",
      "/clientes": "http://localhost:5080",
      "/proveedores": "http://localhost:5080",
      "/comerciales": "http://localhost:5080",
      "/transportistas": "http://localhost:5080",
      "/zonas-reparto": "http://localhost:5080",
      "/tipos-tercero": "http://localhost:5080",
      "/productos": "http://localhost:5080",
      "/familias": "http://localhost:5080",
      "/tarifas": "http://localhost:5080",
      "/formas-pago": "http://localhost:5080",
      "/centros-coste": "http://localhost:5080",
      "/caracteristicas": "http://localhost:5080",
      "/agricultores": "http://localhost:5080",
      "/series": "http://localhost:5080",
      "/divisas": "http://localhost:5080",
      "/tipos-cambio": "http://localhost:5080",
      "/usuarios": "http://localhost:5080",
      "/roles": "http://localhost:5080",
      "/permisos": "http://localhost:5080",
      "/impuestos": "http://localhost:5080",
      "/tipos-iva": "http://localhost:5080",
      "/tokens.css": "http://localhost:5080",
    },
  },
  test: {
    globals: true,
    environment: "jsdom",
    setupFiles: ["./src/test/setup.ts"],
    // Solo pruebas unitarias; los specs e2e de Playwright (e2e/**) los ejecuta `npm run e2e`.
    include: ["src/**/*.test.{ts,tsx}"],
  },
});
