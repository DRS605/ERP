import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
const permiso = vi.hoisted(() => ({ gestionar: true }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => permiso.gestionar || p === "contabilidad.leer", token: "t", usuario: null, empresa: null } }));

import { Contabilidad } from "./Contabilidad";

const DIARIO = [{ id: "a1", ejercicio: 2026, numero: 1, fecha: "2026-01-02", concepto: "Apertura", origen: "Manual", total: 1000, apuntes: [{ id: "p1", cuentaCodigo: "572000", concepto: null, debe: 1000, haber: 0 }, { id: "p2", cuentaCodigo: "100000", concepto: null, debe: 0, haber: 1000 }] }];
const CUENTAS = [{ id: "c1", codigo: "572000", nombre: "Bancos", grupo: 5 }, { id: "c2", codigo: "700000", nombre: "Ventas", grupo: 7 }];

function respuesta(ruta: string) {
  if (ruta === "/contabilidad/diario") return Promise.resolve(DIARIO);
  if (ruta === "/contabilidad/cuentas") return Promise.resolve(CUENTAS);
  return Promise.resolve([]);
}
function montar() {
  return render(<ProveedorToast><Contabilidad /></ProveedorToast>);
}

describe("Contabilidad", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); get.mockImplementation(respuesta); });

  it("muestra el diario y abre el asiento con sus apuntes", async () => {
    montar();
    expect(await screen.findByText("Apertura")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Apertura"));
    expect(await screen.findByText("572000")).toBeInTheDocument();
    expect(screen.getByText("100000")).toBeInTheDocument();
  });

  it("el nuevo asiento marca cuadre/descuadre en vivo", async () => {
    montar();
    await screen.findByText("Apertura");
    fireEvent.click(screen.getByText("+ Nuevo asiento"));
    const debe = screen.getAllByRole("spinbutton");
    // Pon 100 en el primer Debe → descuadre.
    fireEvent.change(debe[0], { target: { value: "100" } });
    expect(screen.getByText("Descuadre")).toBeInTheDocument();
    // Pon 100 en el primer Haber de la segunda línea → cuadra.
    fireEvent.change(debe[3], { target: { value: "100" } });
    expect(screen.getByText("Cuadrado")).toBeInTheDocument();
  });

  it("cambia a la pestaña de plan de cuentas", async () => {
    montar();
    await screen.findByText("Apertura");
    fireEvent.click(screen.getByText("Plan de cuentas"));
    expect(await screen.findByText("Bancos")).toBeInTheDocument();
  });
});

describe("Pendientes de contabilizar", () => {
  const PENDIENTES = [
    { id: "d1", sentido: "Venta", origenTipo: "FacturaVenta", referencia: "FA2026/0007", terceroNombre: "Frutas Levante", fechaDocumento: "2026-12-02", fechaRegistro: "2026-12-02", total: 242, ultimoError: null, cuentaResultado: null },
    { id: "d2", sentido: "Compra", origenTipo: "Gasto", referencia: "Seguro nave", terceroNombre: "Mapfre", fechaDocumento: "2026-12-01", fechaRegistro: "2026-12-01", total: 300, ultimoError: "El periodo está cerrado.", cuentaResultado: "62500001" },
  ];
  const apunte = (cuentaCodigo: string, cuentaNombre: string, debe: number, haber: number, motivo: string | null = null, cuentaNueva = false) => ({ cuentaCodigo, cuentaNombre, concepto: null, debe, haber, motivo, cuentaNueva });
  const CONSUMO = { id: "d3", sentido: "Interno", origenTipo: "Consumo", referencia: "Consumo interno", terceroNombre: "Guantes", fechaDocumento: "2026-12-10", fechaRegistro: "2026-12-10", total: 11, ultimoError: null, cuentaResultado: null };
  let pendientes: typeof PENDIENTES;
  let propuesta: { apuntes: ReturnType<typeof apunte>[]; totalDebe: number; totalHaber: number; impedimento: string | null };

  beforeEach(() => {
    permiso.gestionar = true;
    pendientes = PENDIENTES;
    for (const f of [get, post, put]) f.mockReset();
    propuesta = {
      apuntes: [apunte("43000001", "Frutas Levante", 242, 0), apunte("70010", "Ventas de miel", 0, 150, "Artículo «Miel»", true), apunte("705", "Prestaciones de servicios", 0, 50, "Cuenta general de ingresos"), apunte("477", "IVA repercutido", 0, 42)],
      totalDebe: 242, totalHaber: 242, impedimento: null,
    };
    get.mockImplementation((ruta: string) => {
      if (ruta === "/contabilidad/pendientes") return Promise.resolve(pendientes);
      if (ruta.endsWith("/propuesta")) return Promise.resolve(propuesta);
      if (ruta === "/contabilidad/cuentas-articulo") return Promise.resolve([{ codigo: "700", nombre: "Ventas de mercaderías", enPlan: true }, { codigo: "600", nombre: "Compras de mercaderías", enPlan: true }]);
      return respuesta(ruta);
    });
    put.mockResolvedValue(undefined);
  });
  async function abrir() {
    montar();
    fireEvent.click(screen.getByRole("button", { name: "Pendientes" }));
    await screen.findByText("FA2026/0007");
  }

  it("enseña el asiento propuesto con el porqué de cada cuenta y lo recalcula al fijar otra", async () => {
    await abrir();
    fireEvent.click(screen.getByText("FA2026/0007"));
    const tabla = await screen.findByRole("table", { name: "Asiento propuesto" });
    expect(within(tabla).getByRole("row", { name: /70010/ })).toHaveTextContent("Ventas de miel, se da de altaArtículo «Miel»");
    propuesta = { ...propuesta, apuntes: [apunte("43000001", "Frutas Levante", 242, 0), apunte("700", "Ventas de mercaderías", 0, 200, "Fijada en este documento"), apunte("477", "IVA repercutido", 0, 42)] };
    const cuenta = screen.getByLabelText("Cuenta de ingreso para todo el documento");
    fireEvent.change(cuenta, { target: { value: "700" } });
    fireEvent.blur(cuenta);
    expect(await screen.findByText("Fijada en este documento")).toBeInTheDocument();
    expect(put).toHaveBeenCalledWith("/contabilidad/pendientes/d1/cuenta", { cuenta: "700" });
    const registro = screen.getByLabelText("Fecha de registro");
    fireEvent.change(registro, { target: { value: "2026-12-10" } });
    fireEvent.blur(registro);
    await waitFor(() => expect(put).toHaveBeenCalledWith("/contabilidad/pendientes/d1/fecha-registro", { fecha: "2026-12-10" }));
    post.mockResolvedValue({ contabilizados: 1, errores: [] });
    fireEvent.click(await within(screen.getByRole("dialog")).findByRole("button", { name: "Contabilizar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/contabilidad/pendientes/contabilizar", { ids: ["d1"] }));
    expect(await screen.findByText("FA2026/0007 contabilizado.")).toBeInTheDocument();
  });

  it("un consumo interno pide su cuenta de consumo, solo entre las de gasto", async () => {
    pendientes = [...PENDIENTES, CONSUMO];
    propuesta = { apuntes: [apunte("602", "Compras de otros aprovisionamientos", 11, 0, "Familia «Taller», consumo interno"), apunte("612", "Variación de existencias", 0, 11)], totalDebe: 11, totalHaber: 11, impedimento: null };
    await abrir();
    expect(screen.getAllByText("Consumo interno")).toHaveLength(2);
    fireEvent.click(screen.getByText("Guantes"));
    expect(await screen.findByText("Familia «Taller», consumo interno")).toBeInTheDocument();
    expect(screen.getByLabelText("Cuenta de consumo")).toBeInTheDocument();
    await waitFor(() => expect([...document.querySelectorAll("#pd_cuentas option")].map((o) => o.getAttribute("value"))).toEqual(["600"]));
  });

  it("si no se puede contabilizar dice por qué y no ofrece hacerlo", async () => {
    propuesta = { ...propuesta, impedimento: "El periodo está cerrado hasta el 31/12/2026." };
    await abrir();
    fireEvent.click(screen.getByText("Seguro nave"));
    expect(await screen.findByRole("alert")).toHaveTextContent("No se puede contabilizar: El periodo está cerrado hasta el 31/12/2026.");
    expect(within(screen.getByRole("dialog")).queryByRole("button", { name: "Contabilizar" })).toBeNull();
    expect(screen.getByLabelText("Cuenta de gasto para todo el documento")).toHaveValue("62500001");
  });

  it("contabiliza los seleccionados y dice cuáles no se han podido", async () => {
    await abrir();
    expect(screen.getByText("El periodo está cerrado.")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Seleccionar todos" }));
    post.mockResolvedValue({ contabilizados: 1, errores: [{ id: "d2", referencia: "Seguro nave", codigo: "x", mensaje: "El periodo está cerrado." }] });
    fireEvent.click(screen.getByRole("button", { name: "Contabilizar 2" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/contabilidad/pendientes/contabilizar", { ids: ["d1", "d2"] }));
    expect(await screen.findByText("1 documento contabilizado. Sin contabilizar: Seguro nave (El periodo está cerrado.)")).toBeInTheDocument();
  });

  it("sin permiso para contabilizar solo se consulta", async () => {
    permiso.gestionar = false;
    await abrir();
    expect(screen.queryByRole("checkbox")).toBeNull();
    fireEvent.click(screen.getByText("FA2026/0007"));
    await screen.findByRole("table", { name: "Asiento propuesto" });
    expect(within(screen.getByRole("dialog")).queryByRole("button", { name: "Contabilizar" })).toBeNull();
    expect(screen.getByLabelText("Fecha de registro")).toBeDisabled();
  });
});
