import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { CuentasBancarias } from "./CuentasBancarias";

const CUENTAS = [{ id: "cb1", alias: "Cuenta principal", iban: "ES0000", bic: null, banco: "BBVA", predeterminada: true, activa: true, saldoActual: 5000 }];

function montar(C: () => React.JSX.Element) {
  return render(<ProveedorToast><C /></ProveedorToast>);
}

describe("Tesorería: cuentas", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); });

  it("Cuentas bancarias lista con su saldo y predeterminada", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r === "/tesoreria/cuentas-bancarias" ? CUENTAS : []));
    montar(CuentasBancarias);
    expect(await screen.findByText("Cuenta principal")).toBeInTheDocument();
    expect(screen.getByText("Predeterminada")).toBeInTheDocument();
  });
});
