import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { cleanup, render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { sesion } from "../lib/sesion";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { TiposTercero } from "./TiposTercero";
import {
  ambitoBloqueado, cuerpoTipo, describirTerceros, enumerar, formularioTipoDe, formularioTipoVacio, quienLoLleva, verboTerceros,
  type TipoTercero, type UsoTipoTercero,
} from "../lib/tiposTercero";

// T7d1: tipos de cliente/proveedor (código, ámbito, criterio, uso con reglas y cargos de cada empresa, renombrado, paso a otro tipo).

function token(permisos: string[]) {
  const carga = btoa(JSON.stringify({ sub: "u1", permiso: permisos })).replace(/=+$/, "").replace(/\+/g, "-").replace(/\//g, "_");
  return `cabecera.${carga}.firma`;
}
function entrarCon(permisos: string[]) {
  sesion.guardar({
    token: token(permisos),
    usuario: { id: "u1", email: "ana@empresa.es", nombre: "Ana" } as never,
    empresa: { id: "e1", razonSocial: "Empresa SL" } as never,
  });
}

const fechas = { creadoEn: "2026-03-02T10:00:00Z", actualizadoEn: "2026-11-20T10:00:00Z" };
const HOSTELERIA: TipoTercero = {
  id: "t1", codigo: "HOS", nombre: "Hostelería", ambito: "Ambos", activo: true, observaciones: "Bares, restaurantes y hoteles.",
  clientes: 2, proveedores: 1, ...fechas,
};
const MAYORISTA: TipoTercero = { id: "t2", codigo: "MAY", nombre: "Mayorista", ambito: "Cliente", activo: true, observaciones: null, clientes: 0, proveedores: 0, ...fechas };
const FABRICANTE: TipoTercero = { id: "t3", codigo: null, nombre: "Fabricante", ambito: "Proveedor", activo: true, observaciones: null, clientes: 0, proveedores: 0, ...fechas };
const ANTIGUO: TipoTercero = { id: "t4", codigo: "ANT", nombre: "Canal antiguo", ambito: "Ambos", activo: false, observaciones: null, clientes: 0, proveedores: 0, ...fechas };

const USO_HOSTELERIA: UsoTipoTercero = {
  clientes: [
    { id: "c1", codigo: "10", nombre: "Bar La Plaza", nifFiscal: "77889900D", activo: true, esAcreedor: false },
    { id: "c2", codigo: "11", nombre: "Hotel Ebro", nifFiscal: "B12345674", activo: false, esAcreedor: false },
  ],
  proveedores: [{ id: "p1", codigo: "P7", nombre: "Cafés del Turia SL", nifFiscal: "B12345609", activo: true, esAcreedor: true }],
  otros: [{ origen: "regla_venta", descripcion: "regla de contabilización de ventas", empresa: "Map Technology SL", cantidad: 1 }],
};
const SIN_USO: UsoTipoTercero = { clientes: [], proveedores: [], otros: [] };

function respuesta(ruta: string) {
  if (ruta === "/tipos-tercero") return Promise.resolve([HOSTELERIA, MAYORISTA, FABRICANTE, ANTIGUO]);
  if (ruta === "/tipos-tercero/t1") return Promise.resolve(HOSTELERIA);
  if (ruta === "/tipos-tercero/t2") return Promise.resolve(MAYORISTA);
  if (ruta === "/tipos-tercero/t1/uso") return Promise.resolve(USO_HOSTELERIA);
  if (ruta.endsWith("/uso")) return Promise.resolve(SIN_USO);
  return Promise.resolve([]);
}

const montar = () => render(<ProveedorToast><TiposTercero /></ProveedorToast>);

async function abrir(nombre: string) {
  montar();
  fireEvent.click(await screen.findByText(nombre));
  return screen.findByRole("heading", { name: nombre });
}

describe("Tipos de cliente/proveedor: lógica", () => {
  it("el cuerpo limpia el código y el criterio y exige nombre y código sin espacios", () => {
    expect(cuerpoTipo({ ...formularioTipoDe(HOSTELERIA), codigo: " HOR ", observaciones: "  " }))
      .toEqual({ codigo: "HOR", nombre: "Hostelería", ambito: "Ambos", observaciones: null, activo: true });
    expect(cuerpoTipo({ ...formularioTipoVacio(), nombre: "Mayorista" }).codigo).toBeNull();
    expect(() => cuerpoTipo(formularioTipoVacio())).toThrow("necesita un nombre");
    expect(() => cuerpoTipo({ ...formularioTipoVacio(), nombre: "X", codigo: "MA Y" })).toThrow("no admite espacios");
  });

  it("el ámbito no puede dejar fuera un lado en uso (también por reglas y cargos)", () => {
    expect(ambitoBloqueado(HOSTELERIA, "Proveedor", USO_HOSTELERIA)).toMatch(/clientes/);
    expect(ambitoBloqueado(HOSTELERIA, "Cliente", USO_HOSTELERIA)).toMatch(/proveedores/);
    expect(ambitoBloqueado(HOSTELERIA, "Ambos", USO_HOSTELERIA)).toBeNull();
    const soloRegla: UsoTipoTercero = { ...SIN_USO, otros: [{ origen: "regla_compra", descripcion: "regla de compras", empresa: "E", cantidad: 1 }] };
    expect(ambitoBloqueado({ ...HOSTELERIA, clientes: 0, proveedores: 0 }, "Cliente", soloRegla)).toMatch(/proveedores/);
    expect(ambitoBloqueado({ ...HOSTELERIA, clientes: 0, proveedores: 0 }, "Proveedor", soloRegla)).toBeNull();
    expect(describirTerceros(2, 1)).toBe("2 clientes y 1 proveedor");
    expect(describirTerceros(0, 0)).toBe("");
    // El verbo concuerda: uno solo va en singular; uno de cada, en plural.
    expect(quienLoLleva(0, 1)).toBe("Asignado a 1 proveedor");
    expect(quienLoLleva(1, 1)).toBe("Asignado a 1 cliente y 1 proveedor");
    expect(quienLoLleva(0, 0)).toBe("");
    expect(verboTerceros(1, 0, "pasa", "pasan")).toBe("pasa");
    expect(enumerar(["2 clientes", "", "1 proveedor", "1 regla"])).toBe("2 clientes, 1 proveedor y 1 regla");
  });
});

describe("Tipos de cliente/proveedor: lista y ficha", () => {
  beforeEach(() => {
    get.mockReset(); post.mockReset(); put.mockReset(); del.mockReset();
    get.mockImplementation(respuesta);
    entrarCon(["empresa.ajustes", "cliente.leer"]);
  });
  afterEach(() => sesion.limpiar());

  it("la lista muestra código, a quién se aplica y cuántos lo llevan; los desactivados, a petición", async () => {
    montar();
    const fila = (await screen.findByText("Hostelería")).closest("tr")!;
    expect(fila.textContent).toContain("HOS");
    expect(fila.textContent).toContain("Clientes y proveedores");
    expect(within(fila).getByText("2")).toBeInTheDocument();
    // Un tipo solo de clientes no cuenta proveedores.
    expect(screen.getByText("Mayorista").closest("tr")!.textContent).toContain("—");
    expect(screen.queryByText("Canal antiguo")).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: /Incluir desactivados/ }));
    expect(screen.getByText("Canal antiguo")).toBeInTheDocument();
  });

  it("la ficha avisa de que renombrar cambia el nombre en todo lo que lo lleva y lo guarda", async () => {
    put.mockResolvedValue({ ...HOSTELERIA, nombre: "Horeca" });
    await abrir("Hostelería");
    expect(screen.getByText("· Asignado a 2 clientes y 1 proveedor")).toBeInTheDocument();
    expect(screen.getByLabelText("Criterio de uso")).toHaveValue("Bares, restaurantes y hoteles.");
    expect(screen.getByLabelText("Fecha de alta")).toHaveValue("02/03/2026");
    fireEvent.change(screen.getByLabelText(/^Nombre/), { target: { value: "Horeca" } });
    const aviso = await screen.findByText(/El nuevo nombre se aplicará en todas las empresas/);
    expect(aviso.textContent).toContain("en todas las empresas del grupo: 2 clientes, 1 proveedor y 1 regla de contabilización de ventas (Map Technology SL)");
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/tipos-tercero/t1",
      { codigo: "HOS", nombre: "Horeca", ambito: "Ambos", observaciones: "Bares, restaurantes y hoteles.", activo: true }));
    expect(await screen.findByText("Tipo renombrado a «Horeca» en todos los registros.")).toBeInTheDocument();
  });

  it("tiene precios especiales si se aplica a clientes", async () => {
    entrarCon(["cliente.leer", "cliente.gestionar", "producto.leer"]);
    await abrir("Hostelería");
    fireEvent.click(screen.getByRole("tab", { name: "Precios" }));
    await waitFor(() => expect(get).toHaveBeenCalledWith("/precios-especiales?tipoClienteId=t1"));
    cleanup();
    await abrir("Fabricante");
    expect(screen.queryByRole("tab", { name: "Precios" })).not.toBeInTheDocument();
  });

  it("no deja elegir un ámbito que dejaría fuera a quien ya lo lleva", async () => {
    await abrir("Hostelería");
    await screen.findByRole("tab", { name: /^Uso \(4\)/ });
    const ambito = screen.getByLabelText("Aplicable a");
    expect(within(ambito).getByRole("option", { name: "Solo proveedores" })).toBeDisabled();
    expect(within(ambito).getByRole("option", { name: "Solo clientes" })).toBeDisabled();
    expect(within(ambito).getByRole("option", { name: "Clientes y proveedores" })).not.toBeDisabled();
  });

  it("la pestaña Uso enseña clientes, proveedores y reglas por empresa y pasa los terceros a otro tipo válido", async () => {
    post.mockResolvedValue({ clientes: 2, proveedores: 1, destinoId: "t5", destino: "Restauración" });
    get.mockImplementation((ruta: string) =>
      ruta === "/tipos-tercero"
        ? Promise.resolve([HOSTELERIA, MAYORISTA, FABRICANTE, ANTIGUO, { ...MAYORISTA, id: "t5", codigo: "RES", nombre: "Restauración", ambito: "Ambos" }])
        : respuesta(ruta));
    await abrir("Hostelería");
    fireEvent.click(await screen.findByRole("tab", { name: /^Uso/ }));
    const clientes = await screen.findByRole("table", { name: "Clientes" });
    expect(within(clientes).getByText("Hotel Ebro").closest("tr")!.textContent).toContain("De baja");
    expect(within(screen.getByRole("table", { name: "Proveedores y acreedores" })).getByText("Acreedor")).toBeInTheDocument();
    const otros = screen.getByRole("table", { name: "Reglas, conceptos y precios asignados" });
    expect(otros.textContent).toContain("Regla de contabilización de ventas");
    expect(otros.textContent).toContain("Map Technology SL");
    // Solo destinos activos que valen para clientes y proveedores.
    const destino = screen.getByLabelText("Traspasar clientes y proveedores a");
    expect(within(destino).queryByText(/Mayorista/)).toBeNull();
    expect(within(destino).queryByText(/Fabricante/)).toBeNull();
    expect(within(destino).queryByText(/Canal antiguo/)).toBeNull();
    fireEvent.change(destino, { target: { value: "t5" } });
    fireEvent.click(screen.getByRole("button", { name: "Pasar" }));
    const dialogo = await screen.findByRole("alertdialog");
    expect(dialogo.textContent).toContain("2 clientes y 1 proveedor pasarán a «Restauración»");
    expect(dialogo.textContent).toContain("no cambian");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Pasar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tipos-tercero/t1/traspasar", { destinoId: "t5" }));
    expect(await screen.findByText("2 clientes y 1 proveedor pasan a «Restauración».")).toBeInTheDocument();
  });

  it("sin permiso de ajustes no ofrece pasar los terceros a otro tipo", async () => {
    entrarCon(["cliente.leer"]);
    await abrir("Hostelería");
    fireEvent.click(await screen.findByRole("tab", { name: /^Uso/ }));
    await screen.findByRole("table", { name: "Clientes" });
    expect(screen.queryByLabelText("Traspasar clientes y proveedores a")).toBeNull();
  });

  it("eliminar un tipo en uso explica dónde está; uno sin uso se elimina", async () => {
    del.mockResolvedValue(undefined);
    await abrir("Hostelería");
    await screen.findByRole("tab", { name: /^Uso \(4\)/ });
    fireEvent.click(screen.getByRole("button", { name: "Eliminar" }));
    const bloqueo = await screen.findByRole("alertdialog");
    expect(bloqueo.textContent).toContain("No se puede eliminar «Hostelería»");
    expect(bloqueo.textContent).toContain("Está en uso por 2 clientes, 1 proveedor y 1 regla de contabilización de ventas (Map Technology SL).");
    expect(within(bloqueo).queryByRole("button", { name: "Eliminar" })).toBeNull();
    fireEvent.click(within(bloqueo).getByRole("button", { name: "Entendido" }));

    fireEvent.click(screen.getByRole("button", { name: "Cancelar" }));
    fireEvent.click(await screen.findByText("Mayorista"));
    await screen.findByRole("heading", { name: "Mayorista" });
    await waitFor(() => expect(get).toHaveBeenCalledWith("/tipos-tercero/t2/uso"));
    fireEvent.click(screen.getByRole("button", { name: "Eliminar" }));
    const dialogo = await screen.findByRole("alertdialog");
    expect(dialogo.textContent).toContain("se elimina definitivamente");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Eliminar" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/tipos-tercero/t2"));
    expect(await screen.findByText("Tipo «Mayorista» eliminado.")).toBeInTheDocument();
  });

  it("desactivar deja el tipo a quien ya lo lleva y lo guarda sin tocar lo demás", async () => {
    put.mockResolvedValue({ ...HOSTELERIA, activo: false });
    await abrir("Hostelería");
    fireEvent.click(screen.getByRole("button", { name: "Desactivar" }));
    const dialogo = await screen.findByRole("alertdialog");
    expect(dialogo.textContent).toContain("Los registros existentes (2 clientes y 1 proveedor) lo conservan");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Desactivar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/tipos-tercero/t1", { activo: false }));
    expect(await screen.findByRole("button", { name: "Activar" })).toBeInTheDocument();
  });

  it("el alta pide código, nombre y ámbito y no tiene pestaña de uso", async () => {
    post.mockResolvedValue({ ...MAYORISTA, id: "t9", nombre: "Distribuidor" });
    montar();
    await screen.findByText("Hostelería");
    fireEvent.click(screen.getByRole("button", { name: "+ Nuevo tipo" }));
    await screen.findByRole("heading", { name: "Nuevo tipo de cliente/proveedor" });
    expect(screen.queryByRole("tab", { name: /^Uso/ })).toBeNull();
    fireEvent.change(screen.getByLabelText("Código"), { target: { value: "DIS" } });
    fireEvent.change(screen.getByLabelText(/^Nombre/), { target: { value: "Distribuidor" } });
    fireEvent.change(screen.getByLabelText("Aplicable a"), { target: { value: "Ambos" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tipos-tercero", { codigo: "DIS", nombre: "Distribuidor", ambito: "Ambos", observaciones: null, activo: true }));
    expect(await screen.findByText("Tipo dado de alta.")).toBeInTheDocument();
  });
});
