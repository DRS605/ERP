import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { TiposIva } from "./TiposIva";

const base = { recargoEquivalencia: 0, activo: true, mencionFactura: null as string | null };
const TIPOS = [
  { ...base, id: "t1", codigo: "IVA21", nombre: "IVA general", porcentaje: 21, recargoEquivalencia: 5.2, clase: "Ordinario", repercute: true },
  { ...base, id: "t2", codigo: "CAJA21", nombre: "Criterio de caja 21", porcentaje: 21, clase: "CriterioCaja", repercute: true, mencionFactura: "Régimen especial del criterio de caja" },
  { ...base, id: "t3", codigo: "REAGP12", nombre: "Compensación agrícola", porcentaje: 12, clase: "AgriculturaCompensacion", repercute: true, mencionFactura: "Régimen especial de la agricultura" },
  { ...base, id: "t4", codigo: "OSS20", nombre: "OSS Francia", porcentaje: 20, clase: "VentanillaUnicaOSS", repercute: true },
  { ...base, id: "t5", codigo: "EXP", nombre: "Exportación", porcentaje: 0, clase: "Exportacion", repercute: false, mencionFactura: "Exenta art. 21 LIVA" },
];

function montar() {
  return render(<ProveedorToast><TiposIva /></ProveedorToast>);
}

describe("Tipos de IVA (React)", () => {
  beforeEach(() => {
    get.mockReset(); put.mockReset(); post.mockReset();
    get.mockResolvedValue(TIPOS);
    put.mockResolvedValue({});
    post.mockResolvedValue({});
  });

  it("ofrece las 15 clases del servidor", async () => {
    montar();
    fireEvent.click(await screen.findByText("IVA21"));
    const opciones = Array.from((screen.getByLabelText("Clase") as HTMLSelectElement).options).map((o) => o.value);
    expect(opciones).toEqual(expect.arrayContaining([
      "Ordinario", "Exento", "NoSujeto", "InversionSujetoPasivo", "Importacion", "Intracomunitario", "Viajeros",
      "BienesUsados", "AgenciasViajes", "OroInversion", "CriterioCaja", "AgriculturaCompensacion", "Exportacion", "VentanillaUnicaOSS", "Igic",
    ]));
    expect(opciones).toHaveLength(15);
  });

  it.each([
    ["CAJA21", "t2", "CriterioCaja", 21, "Régimen especial del criterio de caja"],
    ["REAGP12", "t3", "AgriculturaCompensacion", 12, "Régimen especial de la agricultura"],
    ["OSS20", "t4", "VentanillaUnicaOSS", 20, null],
  ])("editar %s conserva su porcentaje y su clase y deja poner la mención", async (codigo, id, clase, porcentaje, mencion) => {
    montar();
    fireEvent.click(await screen.findByText(codigo));
    expect((screen.getByLabelText("Clase") as HTMLSelectElement).value).toBe(clase);
    expect((screen.getByLabelText("Porcentaje (%)") as HTMLInputElement).value).toBe(String(porcentaje));
    expect(screen.getByLabelText("Mención legal en factura")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith(`/tipos-iva/${id}`, expect.objectContaining({ clase, porcentaje, mencionFactura: mencion })));
  });

  it("una clase exenta no pide porcentaje y lo envía a 0, con su mención", async () => {
    montar();
    fireEvent.click(await screen.findByText("EXP"));
    expect(screen.queryByLabelText("Porcentaje (%)")).not.toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Mención legal en factura"), { target: { value: "Exportación exenta (art. 21 LIVA)" } });
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/tipos-iva/t5", expect.objectContaining({ clase: "Exportacion", porcentaje: 0, mencionFactura: "Exportación exenta (art. 21 LIVA)" })));
  });

  it("el IVA ordinario no pide mención y guarda su porcentaje y recargo", async () => {
    montar();
    fireEvent.click(await screen.findByText("IVA21"));
    expect(screen.queryByLabelText("Mención legal en factura")).not.toBeInTheDocument();
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/tipos-iva/t1", expect.objectContaining({ clase: "Ordinario", porcentaje: 21, recargoEquivalencia: 5.2 })));
  });

  it("añade los tipos del IGIC a una empresa que no los tiene, y uno del IGIC no lleva recargo ni mención", async () => {
    const igic = { ...base, id: "t9", codigo: "IGIC7", nombre: "IGIC general (7%)", porcentaje: 7, clase: "Igic", repercute: true };
    post.mockResolvedValue([igic]);
    montar();
    await screen.findByText("IVA21");
    get.mockResolvedValue([...TIPOS, igic]);
    fireEvent.click(screen.getByText("Añadir tipos del IGIC (Canarias)"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tipos-iva/canarias"));
    fireEvent.click(await screen.findByText("IGIC7"));
    expect(screen.queryByText("Añadir tipos del IGIC (Canarias)")).not.toBeInTheDocument();
    expect(screen.queryByLabelText("Recargo equiv. (%)")).not.toBeInTheDocument();
    expect(screen.queryByLabelText("Mención legal en factura")).not.toBeInTheDocument();
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/tipos-iva/t9", expect.objectContaining({ clase: "Igic", porcentaje: 7, recargoEquivalencia: 0 })));
  });
});
