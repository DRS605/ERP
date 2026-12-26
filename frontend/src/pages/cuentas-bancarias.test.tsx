import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { ApiError } from "../lib/api";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { CuentasBancarias } from "./CuentasBancarias";
import { cuerpoCuenta, formularioCuenta, type CuentaBancaria } from "../lib/cuentasBancarias";

const SIN_CONDICIONES = formularioCuenta(null);
const cuenta = (cambios: Partial<CuentaBancaria> = {}): CuentaBancaria => ({
  id: "cb1", codigo: "01", alias: "Operativa", tipo: "Corriente", iban: "ES9121000418450200051332", bic: "CAIXESBBXXX", banco: "CaixaBank", predeterminada: true, activa: true, subcuenta: "57200001",
  identificadorAcreedor: null, sufijoOrdenante: null, acreedorId: "p1", acreedor: "CaixaBank SA", oficina: "0418", gestor: null, telefono: null, email: null, observaciones: null,
  condiciones: { ...(cuerpoCuenta(SIN_CONDICIONES).condiciones as unknown as CuentaBancaria["condiciones"]), gestionPorcentaje: 0.15 }, saldoInicial: 1500, fechaSaldoInicial: "2026-01-01",
  saldoActual: 5000, saldoActualizadoEn: null, saldoContable: 4800, ...cambios,
});
const POLIZA = cuenta({ id: "cb2", codigo: "02", alias: "Póliza Sabadell", tipo: "Credito", iban: "ES7620770024003102575766", banco: "Sabadell", predeterminada: false, subcuenta: "52010001", acreedorId: null, acreedor: null, saldoActual: -20000, saldoContable: null });
const BAJA = cuenta({ id: "cb3", codigo: "03", alias: "Antigua", predeterminada: false, activa: false });
const CUENTAS = [cuenta(), POLIZA, BAJA];

const montar = (ruta: string) =>
  render(<MemoryRouter initialEntries={[ruta]}><ProveedorToast><Routes><Route path="/cuentas-bancarias/:id?" element={<CuentasBancarias />} /></Routes></ProveedorToast></MemoryRouter>);

describe("Cuentas bancarias de la empresa", () => {
  beforeEach(() => {
    [get, post, put, del].forEach((f) => f.mockReset().mockResolvedValue({}));
    get.mockImplementation((r: string) => {
      const suya = CUENTAS.find((c) => r === `/tesoreria/cuentas-bancarias/${c.id}`);
      return Promise.resolve(suya ?? (r === "/tesoreria/cuentas-bancarias" ? CUENTAS : []));
    });
  });

  it("la lista muestra las de alta con su tipo, cuenta contable y saldo, y las de baja a petición", async () => {
    montar("/cuentas-bancarias");
    expect(await screen.findByText("Operativa")).toBeInTheDocument();
    expect(screen.getByText("Póliza de crédito")).toBeInTheDocument();
    expect(screen.getByText("ES91 2100 0418 4502 0005 1332")).toBeInTheDocument();
    expect(screen.getByText("57200001")).toBeInTheDocument();
    expect(screen.queryByText("Antigua")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: /Incluir las de baja/ }));
    expect(screen.getByText("Antigua")).toBeInTheDocument();
  });

  it("una póliza lleva sus condiciones de crédito y se guarda entera", async () => {
    montar("/cuentas-bancarias/cb2?pestana=condiciones");
    expect(await screen.findByRole("heading", { name: "Póliza de crédito" })).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Límite (€)"), { target: { value: "100000" } });
    fireEvent.change(screen.getByLabelText("Vencimiento"), { target: { value: "2027-06-30" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/tesoreria/cuentas-bancarias/cb2", expect.objectContaining({
      tipo: "Credito", subcuenta: "52010001", condiciones: expect.objectContaining({ creditoLimite: 100000, creditoVencimiento: "2027-06-30", gestionPorcentaje: 0.15, transferencia: null }),
    })));
  });

  it("una cuenta corriente no enseña las condiciones de crédito y un error del servidor abre su pestaña", async () => {
    put.mockRejectedValue(new ApiError("El código «02» ya es de la cuenta Póliza Sabadell.", 409, "cuenta.codigo_repetido"));
    montar("/cuentas-bancarias/cb1?pestana=condiciones");
    expect(await screen.findByRole("heading", { name: "Gestión de cobro" })).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Póliza de crédito" })).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    expect(await screen.findByText(/ya es de la cuenta Póliza Sabadell/)).toBeInTheDocument();
    expect(screen.getByLabelText("Código")).toHaveValue("01");
  });

  it("actualiza el saldo del banco y, si está en uso, ofrece la baja en lugar de eliminarla", async () => {
    del.mockRejectedValue(new ApiError("No se puede eliminar la cuenta Póliza Sabadell porque ya tiene remesas.", 409, "cuenta.en_uso"));
    montar("/cuentas-bancarias/cb2");
    fireEvent.click(await screen.findByRole("button", { name: "Actualizar saldo" }));
    fireEvent.change(screen.getByLabelText("Saldo (€)"), { target: { value: "-18500.5" } });
    fireEvent.click(screen.getByRole("button", { name: "Actualizar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/tesoreria/cuentas-bancarias/cb2/saldo", { saldo: -18500.5 }));

    fireEvent.click(await screen.findByRole("button", { name: "Eliminar" }));
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Eliminar" }));
    expect(await screen.findByText(/ya tiene remesas/)).toBeInTheDocument();
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Dar de baja" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/cuentas-bancarias/cb2/baja"));
  });

  it("una nueva propone el código siguiente y exige alias e IBAN", async () => {
    montar("/cuentas-bancarias/nuevo");
    await waitFor(() => expect(screen.getByLabelText("Código")).toHaveAttribute("placeholder", "04"));
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    expect(await screen.findByText("Indica el alias y el IBAN.")).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText(/^Alias/), { target: { value: "Nóminas" } });
    fireEvent.change(screen.getByLabelText(/^IBAN/), { target: { value: "es20 0081 0200 2800 0123 4567" } });
    expect(screen.getByLabelText("Formato del fichero")).toHaveValue("Aef");
    fireEvent.change(screen.getByLabelText("Formato del fichero"), { target: { value: "Cuaderno68" } });
    fireEvent.change(screen.getByLabelText("Número de contrato"), { target: { value: "CF-77" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tesoreria/cuentas-bancarias", expect.objectContaining({ codigo: null, alias: "Nóminas", iban: "ES2000810200280001234567", tipo: "Corriente", saldoInicial: 0, formatoConfirming: "Cuaderno68", contratoConfirming: "CF-77" })));
  });
});
