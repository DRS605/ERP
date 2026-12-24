import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { CuentasBancarias } from "./CuentasBancarias";
import { Cobros } from "./Cobros";

const CUENTAS = [{ id: "cb1", alias: "Cuenta principal", iban: "ES0000", bic: null, banco: "BBVA", predeterminada: true, activa: true, saldoActual: 5000 }];
const CARTERA = {
  alaFecha: "2026-12-10",
  totalPendiente: 1210,
  vencimientos: [{ facturaId: "f1", numeroCompleto: "FA2026/000001", clienteNombre: "ACME SL", numero: 1, totalPlazos: 1, fecha: "2026-11-30", importe: 1210, pendiente: 1210, diasVencido: 10, tramo: "Vencido" }],
};

function montar(C: () => React.JSX.Element) {
  return render(<ProveedorToast><C /></ProveedorToast>);
}

describe("Tesorería: cuentas y cobros", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); });

  it("Cuentas bancarias lista con su saldo y predeterminada", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r === "/tesoreria/cuentas-bancarias" ? CUENTAS : []));
    montar(CuentasBancarias);
    expect(await screen.findByText("Cuenta principal")).toBeInTheDocument();
    expect(screen.getByText("Predeterminada")).toBeInTheDocument();
  });

  it("Cobros lista la cartera y registra un cobro con el pendiente prefijado", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r === "/informes/cartera-vencimientos" ? CARTERA : []));
    post.mockResolvedValue({});
    montar(Cobros);
    expect(await screen.findByText("FA2026/000001")).toBeInTheDocument();
    expect(screen.getByText(/Pendiente total/)).toBeInTheDocument();
    fireEvent.click(screen.getByText("FA2026/000001"));
    expect((await screen.findByLabelText("Importe (€)") as HTMLInputElement).value).toBe("1210");
    fireEvent.click(screen.getByText("Registrar cobro"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/cobros", expect.objectContaining({ facturaId: "f1", importe: 1210 })));
  });
});
