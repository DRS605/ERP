// V1b1 en React: facturar de una vez los albaranes pendientes, y lo que se hace con varias facturas juntas.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), archivo: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put: vi.fn(), del: vi.fn(), archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import { cuerpoPropuesta, filtrosFacturacion, periodoEnPalabras, type FacturaPropuesta, type PropuestaFacturacion } from "../lib/facturacionBloque";
import { hoyIso } from "../lib/hoy";
import { FacturacionEnBloque } from "./FacturacionEnBloque";
import { Facturas } from "./Facturas";

const factura = (n: number, mas: Partial<FacturaPropuesta> = {}): FacturaPropuesta => ({
  clave: `k${n}`, clienteId: `c${n}`, clienteNombre: `Cliente ${n}`, detalle: null, periodoDesde: "2026-11-01", periodoHasta: "2026-11-30", periodoTerminado: true,
  albaranes: [{ id: `a${n}`, numeroCompleto: `ALB2026/00000${n}`, fecha: "2026-11-05", referencia: null, base: 100, parte: false }],
  factura: { serie: null, base: 100, iva: 21, recargo: 0, retencion: 0, total: 121, formaPago: "Giro", vencimientos: [{ numero: 1, fecha: "2026-12-31", importe: 121 }], avisoRiesgo: null },
  impedimento: null, codigoImpedimento: null, avisos: [], peticion: { albaranIds: [`a${n}`], totalPrevisto: 121 }, ...mas,
});
const PROPUESTA: PropuestaFacturacion = {
  fechaEmision: "2026-12-23", sinPreparar: 0, avisos: [],
  facturas: [
    factura(1, { detalle: "Tienda Norte", avisos: ["Pide confirmación por escrito."], albaranes: [{ id: "a1", numeroCompleto: "ALB2026/000001", fecha: "2026-11-05", referencia: "Obra 7", base: 60, parte: true }, { id: "a11", numeroCompleto: "ALB2026/000011", fecha: "2026-11-09", referencia: null, base: 40, parte: false }] }),
    factura(2, { periodoDesde: "2026-12-16", periodoHasta: "2026-12-31", periodoTerminado: false }),
    factura(3, { factura: null, peticion: null, impedimento: "El cliente supera su límite de riesgo.", codigoImpedimento: "riesgo.superado" }),
  ],
  fuera: [{ id: "a9", numeroCompleto: "ALB2026/000009", fecha: "2026-11-20", clienteNombre: "Bar Sol", motivo: "Tiene líneas sin precio.", elegido: false }],
};
const MAESTROS: Record<string, unknown> = {
  "/zonas-reparto": [{ id: "z1", codigo: "N", nombre: "Norte", activa: true }], "/comerciales": [{ id: "co1", nombre: "Ana", activo: true }], "/formas-pago": [{ id: "fp1", nombre: "Giro", activo: true }],
  "/tipos-tercero": [{ id: "t1", nombre: "Mayorista", ambito: "Cliente", activo: true }, { id: "t2", nombre: "Transporte", ambito: "Proveedor", activo: true }],
  "/facturas/lista": {
    hayMas: false, facturas: [
      { id: "f2", numeroCompleto: "FA2026/000002", tipo: "Ordinaria", clienteNombre: "Dos SL", fechaEmision: "2026-12-02", situacion: "PorCobrar", cobrado: 0, pendiente: 20, total: 20 },
      { id: "f1", numeroCompleto: "FA2026/000001", tipo: "Ordinaria", clienteNombre: "Uno SL", fechaEmision: "2026-12-01", situacion: "PorCobrar", cobrado: 0, pendiente: 10, total: 10 },
    ],
  },
};
const hecha = (n: number) => ({ facturaId: `f${n}`, numeroCompleto: `FA2026/00000${n}`, total: 121, avisoRiesgo: null, error: null, codigoError: null });
let propuesta = PROPUESTA;
let emitir: (tanda: { albaranIds: string[] }[]) => Promise<unknown>;

function montar(ruta = "/facturacion-bloque") {
  const router = createMemoryRouter([{ path: "/facturacion-bloque", element: <FacturacionEnBloque /> }, { path: "/facturas/:id?", element: <Facturas /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const boton = (nombre: string | RegExp) => screen.getByRole("button", { name: nombre });
const propuestasPedidas = () => post.mock.calls.filter((c) => c[0] === "/albaranes-venta/facturacion/propuesta");
const emisiones = () => post.mock.calls.filter((c) => c[0] === "/albaranes-venta/facturacion");
/** Emite las marcadas, con su confirmación. */
const emitirMarcadas = (n: string) => {
  fireEvent.click(boton(`Emitir ${n}`));
  fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: `Emitir ${n}` }));
};

describe("Facturar en bloque", () => {
  beforeEach(() => {
    [get, post, archivo].forEach((f) => f.mockReset());
    permisos.sin = "";
    propuesta = PROPUESTA;
    emitir = (tanda) => Promise.resolve(tanda.map((t) => hecha(Number(t.albaranIds[0].slice(1)))));
    get.mockImplementation((r: string) => Promise.resolve(MAESTROS[r.split("?")[0]] ?? []));
    post.mockImplementation((r: string, cuerpo: never) => (r.endsWith("/propuesta") ? Promise.resolve(propuesta) : r === "/albaranes-venta/facturacion" ? emitir(cuerpo) : Promise.resolve(undefined)));
    globalThis.URL.createObjectURL = vi.fn(() => "blob:x");
    globalThis.URL.revokeObjectURL = vi.fn();
  });

  it("propone las facturas y solo marca las que se pueden emitir y no esperan más entregas", async () => {
    montar();
    const tabla = await screen.findByRole("table", { name: "Facturas a emitir" });
    expect(within(tabla).getByLabelText("Emitir la de Cliente 1, Tienda Norte")).toBeChecked();
    expect(within(tabla).getByLabelText("Emitir la de Cliente 2")).not.toBeChecked();
    expect(within(tabla).getByLabelText("Emitir la de Cliente 3")).toBeDisabled();
    expect(tabla).toHaveTextContent("El cliente supera su límite de riesgo.");
    expect(tabla).toHaveTextContent("Pide confirmación por escrito.");
    expect(tabla).toHaveTextContent("noviembre de 2026");
    expect(tabla).toHaveTextContent("Del 16 al 31 de diciembreSin terminar");
    expect(screen.getByText("1 de 3 facturas")).toBeInTheDocument();
    expect(screen.getByText("1 con periodo sin finalizar y posibles entregas pendientes. Selecciónala para emitirla ahora.")).toBeInTheDocument();
    fireEvent.click(within(tabla).getByLabelText("Emitir todas"));
    expect(boton("Emitir 2 facturas")).toBeEnabled();
    expect(screen.getByText("2 de 3 facturas").closest("div")).toHaveTextContent("242,00");
    fireEvent.click(within(tabla).getByLabelText("Emitir todas"));
    expect(boton("Emitir facturas")).toBeDisabled();
    // Lo que no entra, con su porqué.
    const fuera = screen.getByRole("region", { name: "Albaranes excluidos" });
    expect(fuera).toHaveTextContent("ALB2026/000009");
    expect(fuera).toHaveTextContent("Tiene líneas sin precio.");
    expect(within(fuera).queryByText("Volver a incluir")).toBeNull();
  });

  it("cada factura enseña sus albaranes y se puede dejar alguno fuera y volver a incluirlo", async () => {
    montar();
    await screen.findByRole("table", { name: "Facturas a emitir" });
    fireEvent.click(boton("2 albaranes"));
    const suyos = screen.getByRole("table", { name: "Albaranes de Cliente 1, Tienda Norte" });
    expect(suyos).toHaveTextContent("ALB2026/000001Parcial");
    propuesta = { ...PROPUESTA, fuera: [...PROPUESTA.fuera, { id: "a11", numeroCompleto: "ALB2026/000011", fecha: "2026-11-09", clienteNombre: "Cliente 1", motivo: "Lo has dejado fuera.", elegido: true }] };
    fireEvent.click(within(suyos).getByLabelText("Excluir ALB2026/000011"));
    fireEvent.click(await screen.findByText("Volver a incluir"));
    await waitFor(() => expect(propuestasPedidas()).toHaveLength(3));
    expect(propuestasPedidas().map((c) => (c[1] as { albaranesFuera: string[] | null }).albaranesFuera)).toEqual([null, ["a11"], null]);
  });

  it("los filtros vuelven a calcular; lo que no se elige no se manda", async () => {
    montar();
    await screen.findByRole("table", { name: "Facturas a emitir" });
    expect(propuestasPedidas()[0][1]).toEqual({ fechaEmision: hoyIso(), desde: null, hasta: null, clienteId: null, tipoCliente: null, zonaId: null, comercialId: null, almacenId: null, periodicidad: null, agrupacion: null, serie: null, formaPagoId: null, albaranesFuera: null });
    fireEvent.change(screen.getByLabelText("Facturar a"), { target: { value: "Quincenal" } });
    fireEvent.change(screen.getByLabelText("Facturas de cada cliente"), { target: { value: "PorAlbaran" } });
    fireEvent.click(boton("Más opciones"));
    fireEvent.change(screen.getByLabelText("Tipo de cliente"), { target: { value: "Mayorista" } });
    fireEvent.change(screen.getByLabelText("Zona de reparto"), { target: { value: "z1" } });
    expect(within(screen.getByLabelText("Tipo de cliente")).queryByText("Transporte")).toBeNull();
    await waitFor(() => expect(propuestasPedidas()).toHaveLength(2));
    expect(propuestasPedidas()[1][1]).toMatchObject({ periodicidad: "Quincenal", agrupacion: "PorAlbaran", tipoCliente: "Mayorista", zonaId: "z1" });
    fireEvent.click(boton("Menos opciones"));
    expect(boton("Más opciones (2)")).toBeInTheDocument();
  });

  it("si se pasa del riesgo, quien puede lo factura pidiéndolo expresamente; quien no, ni lo ve", async () => {
    montar();
    await screen.findByRole("table", { name: "Facturas a emitir" });
    expect(propuestasPedidas()[0][2]).toBeUndefined();
    fireEvent.click(screen.getByLabelText("Incluir clientes por encima del límite de riesgo"));
    await waitFor(() => expect(propuestasPedidas()).toHaveLength(2));
    expect(propuestasPedidas()[1][2]).toEqual({ "X-Forzar-Riesgo": "true" });
    await waitFor(() => expect(boton("Emitir 1 factura")).toBeEnabled());
    emitirMarcadas("1 factura");
    await screen.findByText("1 factura emitida");
    expect(emisiones()[0][2]).toEqual({ "X-Forzar-Riesgo": "true" });
  });

  it("sin permiso para pasar el límite no se ofrece", async () => {
    permisos.sin = "riesgo.forzar";
    montar();
    await screen.findByRole("table", { name: "Facturas a emitir" });
    expect(screen.queryByLabelText(/por encima del límite/)).toBeNull();
  });

  it("emite de pocas en pocas, dice las que no se han hecho y luego las imprime y las envía juntas", async () => {
    propuesta = { ...PROPUESTA, facturas: [1, 2, 3, 4, 5, 6, 7].map((n) => factura(n)) };
    emitir = (tanda) => Promise.resolve(tanda.map((t) => (t.albaranIds[0] === "a6" ? { facturaId: null, numeroCompleto: null, total: null, avisoRiesgo: null, error: "Ya está facturado.", codigoError: "albaranventa.facturado" } : hecha(Number(t.albaranIds[0].slice(1))))));
    montar();
    await waitFor(() => expect(boton("Emitir 7 facturas")).toBeEnabled());
    fireEvent.click(boton("Emitir 7 facturas"));
    expect(screen.getByRole("alertdialog")).toHaveTextContent("Con fecha 23/12/2026, por 847,00 €");
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Emitir 7 facturas" }));
    await screen.findByText("6 facturas emitidas");
    expect(emisiones().map((c) => (c[1] as unknown[]).length)).toEqual([5, 2]);
    expect((emisiones()[0][1] as unknown[])[0]).toEqual({ albaranIds: ["a1"], totalPrevisto: 121 });
    expect(screen.getByRole("region", { name: "Facturas no emitidas" })).toHaveTextContent("Cliente 6ALB2026/000006Ya está facturado.");
    expect(screen.getByRole("toolbar")).toHaveTextContent("726,00");

    archivo.mockResolvedValue(new Blob());
    fireEvent.click(boton("Imprimir en un PDF"));
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/facturas/impresion", { ids: ["f1", "f2", "f3", "f4", "f5", "f7"] }));

    post.mockImplementation((r: string) => (r === "/facturas/f3/enviar" ? Promise.reject(new Error("El cliente no tiene ningún email.")) : Promise.resolve(undefined)));
    fireEvent.click(boton("Enviar por correo"));
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Enviar" }));
    expect(await screen.findByText("5 facturas enviadas.")).toBeInTheDocument();
    expect(screen.getByRole("alert")).toHaveTextContent("1 no enviada:FA2026/000003 de Cliente 3: El cliente no tiene ningún email.");

    fireEvent.click(boton("Preparar las pendientes"));
    await screen.findByLabelText("Fecha de las facturas");
  });

  it("se puede parar, y si se corta la conexión no se da por hecho nada", async () => {
    propuesta = { ...PROPUESTA, facturas: [1, 2, 3, 4, 5, 6, 7].map((n) => factura(n)) };
    let seguir: (() => void) | undefined;
    emitir = (tanda) => new Promise((hecho) => { seguir = () => hecho(tanda.map((t) => hecha(Number(t.albaranIds[0].slice(1))))); });
    montar();
    await waitFor(() => expect(boton("Emitir 7 facturas")).toBeEnabled());
    emitirMarcadas("7 facturas");
    await screen.findByText("0 de 7");
    fireEvent.click(boton("Parar"));
    expect(boton("Parando…")).toBeDisabled();
    seguir?.();
    await screen.findByText("5 facturas emitidas");
    expect(screen.getByText("Proceso detenido: quedan 2 sin emitir.")).toBeInTheDocument();
    expect(emisiones()).toHaveLength(1);

    emitir = () => Promise.reject(new Error("Failed to fetch."));
    fireEvent.click(boton("Preparar las pendientes"));
    await waitFor(() => expect(boton("Emitir 7 facturas")).toBeEnabled());
    emitirMarcadas("7 facturas");
    await screen.findByText("0 facturas emitidas");
    expect(screen.getByRole("alert")).toHaveTextContent("La última factura puede haberse emitido");
    expect(emisiones()).toHaveLength(2);
  });

  it("con los albaranes elegidos en otra pantalla se preparan solo esos", async () => {
    montar("/facturacion-bloque?albaranes=a1");
    expect(await screen.findByText("1 albarán seleccionado.", { exact: false })).toBeInTheDocument();
    await waitFor(() => expect(propuestasPedidas()[0]?.[1]).toMatchObject({ albaranIds: ["a1"] }));
    fireEvent.click(boton("Todos los pendientes"));
    await waitFor(() => expect(propuestasPedidas().slice(-1)[0][1]).not.toHaveProperty("albaranIds"));
  });

  it("la lista de facturas también imprime y envía las elegidas", async () => {
    archivo.mockResolvedValue(new Blob());
    montar("/facturas");
    await screen.findByText("FA2026/000001");
    fireEvent.click(screen.getByLabelText("Seleccionar FA2026/000002"));
    expect(screen.getByRole("toolbar")).toHaveTextContent("1 seleccionada · 20,00");
    fireEvent.click(screen.getByLabelText("Seleccionar todas las facturas mostradas"));
    expect(screen.getByRole("toolbar")).toHaveTextContent("2 seleccionadas · 30,00");
    fireEvent.click(boton("Imprimir en un PDF"));
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/facturas/impresion", { ids: ["f1", "f2"] }));
    fireEvent.click(boton("Quitar la selección"));
    expect(screen.queryByRole("toolbar")).toBeNull();
  });

  it("los periodos se dicen como se habla", () => {
    expect(periodoEnPalabras("2026-02-01", "2026-02-28")).toBe("febrero de 2026");
    expect(periodoEnPalabras("2028-02-01", "2028-02-28")).toBe("Del 1 al 28 de febrero");
    expect(periodoEnPalabras("2026-12-14", "2026-12-20")).toBe("Del 14 al 20 de diciembre");
    expect(periodoEnPalabras("2026-12-23", "2026-12-23")).toBe("23/12/2026");
    expect(cuerpoPropuesta({ ...filtrosFacturacion(), desde: "2026-01-01" }, ["x"])).toMatchObject({ desde: "2026-01-01", hasta: null, albaranesFuera: ["x"] });
  });
});
