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
  {
    ...base, id: "t5", codigo: "EXP", nombre: "Exportación", porcentaje: 0, clase: "Exportacion", repercute: false, mencionFactura: "Exenta art. 21 LIVA",
    enBienes: { regimen: "02", calificacion: "E2" }, enServicios: { regimen: "01", calificacion: "N2" },
  },
  {
    ...base, id: "t6", codigo: "ALQ21", nombre: "Alquiler de local", porcentaje: 21, clase: "Ordinario", repercute: true, claveRegimen: "11",
    enBienes: { regimen: "11", calificacion: "S1" }, enServicios: { regimen: "11", calificacion: "S1" },
  },
];
const CLAVES = {
  regimenes: [{ codigo: "01", nombre: "Régimen general" }, { codigo: "02", nombre: "Exportación" }, { codigo: "11", nombre: "Arrendamiento de local de negocio" }],
  regimenesIgic: [{ codigo: "01", nombre: "Régimen general" }, { codigo: "17", nombre: "Comerciante minorista" }],
  calificaciones: [{ codigo: "S1", nombre: "Sujeta y no exenta" }, { codigo: "E2", nombre: "Exenta por el artículo 21 (exportaciones)" }],
  clases: [
    { clase: "Ordinario", bienes: { regimen: "01", calificacion: "S1" }, servicios: { regimen: "01", calificacion: "S1" } },
    { clase: "Exportacion", bienes: { regimen: "02", calificacion: "E2" }, servicios: { regimen: "01", calificacion: "N2" } },
  ],
};
/** Lo que responde el servidor: las claves o la lista. */
const responder = (lista: unknown) => (ruta: string) => Promise.resolve(ruta === "/tipos-iva/claves" ? CLAVES : lista);
const opciones = (campo: string) => Array.from((screen.getByLabelText(campo) as HTMLSelectElement).options).map((o) => o.textContent);

function montar() {
  return render(<ProveedorToast><TiposIva /></ProveedorToast>);
}

describe("Tipos de IVA (React)", () => {
  beforeEach(() => {
    get.mockReset(); put.mockReset(); post.mockReset();
    get.mockImplementation(responder(TIPOS));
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

  it("dice cómo se declara cada tipo y deja darle otra clave de régimen u otra calificación", async () => {
    montar();
    expect(await screen.findByText("02 / 01 · E2 / N2")).toBeInTheDocument();
    fireEvent.click(screen.getByText("ALQ21"));
    await waitFor(() => expect(opciones("Clave de régimen")).toEqual(["Según clase (01)", "01 · Régimen general", "02 · Exportación", "11 · Arrendamiento de local de negocio"]));
    expect((screen.getByLabelText("Clave de régimen") as HTMLSelectElement).value).toBe("11");
    fireEvent.change(screen.getByLabelText("Calificación"), { target: { value: "S1" } });
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/tipos-iva/t6", expect.objectContaining({ claveRegimen: "11", calificacion: "S1" })));
  });

  it("al cambiar de clase vuelve a las claves de la nueva", async () => {
    montar();
    fireEvent.click(await screen.findByText("ALQ21"));
    fireEvent.change(screen.getByLabelText("Clase"), { target: { value: "Exportacion" } });
    await waitFor(() => expect(opciones("Clave de régimen")[0]).toBe("Según clase (02 / 01)"));
    expect(opciones("Calificación")[0]).toBe("Según clase (E2 / N2)");
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/tipos-iva/t6", expect.objectContaining({ clase: "Exportacion", claveRegimen: null, calificacion: null })));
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
    get.mockImplementation(responder([...TIPOS, igic]));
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
