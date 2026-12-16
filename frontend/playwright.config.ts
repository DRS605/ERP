import { defineConfig } from "@playwright/test";

// Pruebas e2e contra la app real (host .NET sirviendo /app). La URL base y, en local, el binario
// de Chromium se toman de variables de entorno; en CI, Playwright usa el navegador que instala.
const baseURL = process.env.E2E_BASE_URL || "http://localhost:8080";

export default defineConfig({
  testDir: "./e2e",
  globalSetup: "./e2e/global-setup.ts",
  timeout: 30_000,
  expect: { timeout: 10_000 },
  fullyParallel: false,
  workers: 1,
  retries: process.env.CI ? 1 : 0,
  reporter: [["list"], ["html", { open: "never" }]],
  use: {
    baseURL,
    storageState: "e2e/.auth/state.json",
    headless: true,
    trace: "off",
    launchOptions: {
      args: ["--no-sandbox"],
      // En local se puede apuntar al Chromium preinstalado; en CI queda sin definir.
      executablePath: process.env.PW_CHROMIUM || undefined,
    },
  },
  projects: [{ name: "chromium" }],
});
