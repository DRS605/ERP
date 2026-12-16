import { chromium, request } from "@playwright/test";
import { mkdirSync } from "node:fs";
import { dirname } from "node:path";

// La suite es auto-sembrada: no depende de datos preexistentes. Antes de las pruebas registra un
// usuario y crea su empresa por API (contra una base limpia en CI), inicia sesión por la UI y
// guarda el estado de sesión (localStorage) para que los specs arranquen ya autenticados.

const LETRAS = "TRWAGMYFPDXBNJZSQVHLCKE";
function generarNif(): string {
  const n = Math.floor(Math.random() * 100_000_000);
  return String(n).padStart(8, "0") + LETRAS[n % 23];
}

const ESTADO = "e2e/.auth/state.json";

export default async function globalSetup() {
  const baseURL = process.env.E2E_BASE_URL || "http://localhost:8080";
  const email = `e2e+${Date.now()}@alxorcore.es`;
  const contrasena = "Clave1234!";

  const api = await request.newContext({ baseURL });
  const reg = await api.post("/auth/registro", { data: { email, nombre: "E2E", contrasena } });
  if (!reg.ok()) throw new Error(`registro falló (${reg.status()}): ${await reg.text()}`);
  const login = await api.post("/auth/login", { data: { email, contrasena } });
  if (!login.ok()) throw new Error(`login falló (${login.status()}): ${await login.text()}`);
  const token = ((await login.json()) as { token: string }).token;
  const emp = await api.post("/empresas", {
    headers: { Authorization: `Bearer ${token}` },
    data: { nif: generarNif(), razonSocial: "E2E Core SL" },
  });
  if (!emp.ok()) throw new Error(`crear empresa falló (${emp.status()}): ${await emp.text()}`);
  await api.dispose();

  mkdirSync(dirname(ESTADO), { recursive: true });
  const browser = await chromium.launch({
    args: ["--no-sandbox"],
    executablePath: process.env.PW_CHROMIUM || undefined,
  });
  const page = await browser.newPage({ baseURL });
  await page.goto("/app/login");
  await page.fill("#email", email);
  await page.fill("#pass", contrasena);
  await page.click('button:has-text("Entrar")');
  // Con una sola empresa, la UI la selecciona sola y entra a /app/inicio.
  await page.waitForURL("**/app/inicio", { timeout: 15_000 });
  await page.context().storageState({ path: ESTADO });
  await browser.close();
}
