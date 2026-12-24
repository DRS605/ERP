import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { MemoryRouter } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, put } = vi.hoisted(() => ({ get: vi.fn(), put: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, put } }));
vi.mock("../lib/hoy", async (original) => ({ ...(await original<typeof import("../lib/hoy")>()), hoyIso: () => "2026-12-10" }));

import { CierrePeriodos, finDelTrimestrePasado } from "./CierrePeriodos";

const CIERRES = [
  { tipo: "Factura", nombre: "Facturas", fecha: "2026-09-30", cambiadoPor: "Ana Ruiz", cambiadoEn: "2026-10-05T09:15:00Z" },
  { tipo: "AlbaranVenta", nombre: "Albaranes de venta", fecha: null, cambiadoPor: null, cambiadoEn: null },
];
const abrir = async () => {
  render(<MemoryRouter><ProveedorToast><CierrePeriodos /></ProveedorToast></MemoryRouter>);
  await screen.findByText("Facturas");
};
const campo = (nombre: string) => screen.getByLabelText<HTMLInputElement>(`${nombre}: cerrado hasta`);

describe("Cierre de periodos", () => {
  beforeEach(() => {
    get.mockReset().mockImplementation((ruta: string) => Promise.resolve(ruta === "/parametros/bloqueos" ? CIERRES
      : ruta.endsWith("hasta=2026-11-30") ? [{ que: "Albaranes de venta por facturar", cuantos: 4, ruta: "/albaranes?estado=pendientes&hasta=2026-11-30" }] : []));
    put.mockReset().mockResolvedValue(undefined);
  });

  it("dice hasta cuándo está cerrado cada documento, quién lo cerró y lo que queda a medias", async () => {
    await abrir();
    expect(campo("Facturas").value).toBe("2026-09-30");
    expect(screen.getByRole("row", { name: /Facturas/ })).toHaveTextContent("Cerrado por Ana Ruiz el 05/10/2026");
    expect(campo("Albaranes de venta").value).toBe("");
    const pendiente = await screen.findByRole("table", { name: "Documentos pendientes" });
    expect(within(pendiente).getByRole("row", { name: /por facturar/ })).toHaveTextContent("4");
    fireEvent.click(screen.getByRole("button", { name: "Trimestre pasado" }));
    expect(await screen.findByText("Sin documentos pendientes.")).toBeInTheDocument();
  });

  it("cierra todos de una vez y solo manda los que cambian", async () => {
    await abrir();
    expect(screen.getByRole("button", { name: "Guardar" })).toBeDisabled();
    fireEvent.click(screen.getByRole("button", { name: "Trimestre pasado" }));
    fireEvent.click(screen.getByRole("button", { name: "Aplicar a todos" }));
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/parametros/bloqueos", [{ tipo: "AlbaranVenta", fecha: "2026-09-30" }]));
  });

  it("avisa antes de volver a abrir lo que ya estaba cerrado", async () => {
    await abrir();
    fireEvent.change(campo("Facturas"), { target: { value: "2026-06-30" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    expect(put).not.toHaveBeenCalled();
    const aviso = await screen.findByRole("alertdialog");
    expect(aviso).toHaveTextContent("Facturas: desde el 01/07/2026.");
    fireEvent.click(within(aviso).getByRole("button", { name: "Cancelar" }));
    fireEvent.click(screen.getByRole("button", { name: "Reabrir Facturas" }));
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    const otro = await screen.findByRole("alertdialog");
    expect(otro).toHaveTextContent("Facturas: todas las fechas.");
    fireEvent.click(within(otro).getByRole("button", { name: "Reabrir" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/parametros/bloqueos", [{ tipo: "Factura", fecha: null }]));
  });

  it("sabe cuándo acabó el trimestre pasado", () => {
    expect(["2026-12-10", "2026-10-01", "2026-05-31", "2026-01-15"].map(finDelTrimestrePasado)).toEqual(["2026-09-30", "2026-09-30", "2026-03-31", "2025-12-31"]);
  });
});
