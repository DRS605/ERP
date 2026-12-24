// AL3 en React: documentos de almacén con varias líneas, sus motivos, la baja de lo caducado y todos los movimientos.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { gestionar: true } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== "inventario.gestionar" || permisos.gestionar, token: "t", usuario: null, empresa: null } }));

import { cuerpoLineas, lineaEscrita, lineasCopiadas, type DocumentoAlmacen, type MotivoAlmacen } from "../lib/documentosAlmacen";
import { hoyIso } from "../lib/hoy";
import { Caducidades } from "./Caducidades";
import { DocumentosAlmacen } from "./DocumentosAlmacen";
import { MotivosAlmacen } from "./MotivosAlmacen";
import { MovimientosAlmacen } from "./MovimientosAlmacen";

const motivo = (id: string, nombre: string, mas: Partial<MotivoAlmacen>): MotivoAlmacen => ({
  id, codigo: id.toUpperCase(), nombre, clase: "General", paraEntradas: false, paraSalidas: false, paraRegularizaciones: false, paraConsumos: false, paraTraspasos: false, pideExplicacion: false, activo: true, ...mas,
});
const MOTIVOS = [
  motivo("inicial", "Existencias iniciales", { clase: "Inicial", paraEntradas: true }),
  motivo("caducado", "Producto caducado", { clase: "Caducidad", paraSalidas: true }),
  motivo("robo", "Robo o extravío", { clase: "Robo", paraSalidas: true, pideExplicacion: true }),
  motivo("inventario", "Diferencia de inventario", { clase: "Inventario", paraRegularizaciones: true }),
];
const ZUMO = { id: "z", referencia: "ZUMO", nombre: "Zumo de naranja", unidad: "botella", seguimiento: "Lote", controlarStock: true };
const PAPEL = { id: "p", referencia: "PAPEL", nombre: "Papel", unidad: "paquete", seguimiento: "Ninguno", controlarStock: true };
const hueco = (lote: string | null, cantidad: number, estado = "Servible", caducidad: string | null = null) => ({ ubicacionId: "u1", ubicacion: "B-01", lote, caducidad, entrada: null, cantidad, estado });
const DOCUMENTO: DocumentoAlmacen = {
  id: "d1", tipo: "Salida", estado: "Registrado", numero: "SAL2026/000001", fecha: "2026-12-20", almacenId: "a1", almacen: "Central", motivoId: "caducado", motivo: "Producto caducado", clase: "Caducidad",
  proveedorId: null, proveedor: null, referencia: "DI-1", persona: "Gestor de residuos", centroCosteId: null, centroCoste: null, proyectoId: null, proyecto: null, observaciones: null, importe: -8.1,
  creadoPorNombre: "Rosa", creadoEn: "2026-12-20T09:00:00Z", registradoPorNombre: "Rosa", registradoEn: "2026-12-20T09:05:00Z", anuladoPorNombre: null, anuladoEn: null, motivoAnulacion: null,
  lineas: [{
    id: "l1", orden: 1, productoId: "z", codigo: "ZUMO", articulo: "Zumo de naranja", unidad: "botella", cantidad: 6, habia: null, variacion: -6, ubicacionId: "u1", ubicacion: "B-01", lote: "Z-1", loteId: "lz1",
    caducidad: "2026-12-19", fechaFabricacion: null, loteProveedor: null, costeUnitario: 1.35, costeEstimado: true, importe: -8.1, centroCosteId: null, centroCoste: null, exacta: true, observaciones: null,
  }],
};
const RESUMEN = { ...DOCUMENTO, articulos: "Zumo de naranja", lineas: 1, usuario: "Rosa" };

const BASE: Record<string, unknown> = {
  "/inventario/documentos": { documentos: [RESUMEN], hayMas: false },
  "/inventario/documentos/d1": DOCUMENTO,
  "/inventario/motivos": MOTIVOS,
  "/inventario/almacenes": [{ id: "a1", codigo: "C", nombre: "Central", activo: true, esPrincipal: true }, { id: "a2", codigo: "T", nombre: "Tienda", activo: true }],
  "/inventario/ubicaciones": [{ id: "u1", almacenId: "a1", codigo: "B-01", nombre: null, activa: true }],
  "/productos": [ZUMO, PAPEL],
  "/productos/buscar": { elementos: [ZUMO] },
  "/inventario/disponibilidad/z": { porAlmacen: [{ almacenId: "a1", huecos: [hueco("Z-2", 40), hueco("Z-1", 6, "Caducado", "2026-12-19")] }] },
  "/inventario/disponibilidad/p": { porAlmacen: [{ almacenId: "a1", huecos: [hueco(null, 10)] }] },
  "/inventario/coste/z": { importe: 13.5 },
};
const responder = (mas: Record<string, unknown> = {}) => get.mockImplementation((r: string) => Promise.resolve({ ...BASE, ...mas }[r.split("?")[0]] ?? []));
const PANTALLAS = [
  { path: "/documentos-almacen/:id?", element: <DocumentosAlmacen /> }, { path: "/motivos-almacen", element: <MotivosAlmacen /> }, { path: "/movimientos-almacen", element: <MovimientosAlmacen /> },
  { path: "/caducidades", element: <Caducidades /> }, { path: "*", element: <p>otra pantalla</p> },
];
function montar(ruta: string) {
  const router = createMemoryRouter(PANTALLAS, { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const escribir = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
async function anadirZumo() {
  escribir("Añadir un artículo", "zum");
  fireEvent.mouseDown(await screen.findByRole("option", { name: /ZUMO Zumo de naranja/ }));
}

describe("Documentos de almacén", () => {
  beforeEach(() => {
    [get, post, put, del, archivo].forEach((f) => f.mockReset());
    permisos.gestionar = true;
    responder();
  });

  it("la lista filtra en el servidor y abre cada documento en su página", async () => {
    const router = montar("/documentos-almacen");
    expect(await screen.findByText("SAL2026/000001")).toBeInTheDocument();
    escribir("Tipo", "Salida");
    escribir("Desde", "2026-12-01");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/inventario/documentos?tipo=Salida&desde=2026-12-01"));
    fireEvent.click(await screen.findByText("SAL2026/000001"));
    expect(await screen.findByRole("heading", { name: "Salida SAL2026/000001" })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/documentos-almacen/d1");
    const linea = within(screen.getByRole("table", { name: "Artículos del documento" }));
    expect(linea.getByText("6 botellas")).toBeInTheDocument();
    expect(linea.getAllByText(/8,10/)).toHaveLength(1);
    fireEvent.click(linea.getByRole("button", { name: "Z-1" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/lotes/lz1"));
  });

  it("una salida dice de dónde sale cada cosa, avisa de lo que no hay y se registra", async () => {
    post.mockResolvedValue(DOCUMENTO);
    const router = montar("/documentos-almacen/nuevo?tipo=Salida");
    await screen.findByRole("option", { name: "Robo o extravío" });
    expect(screen.queryByRole("option", { name: "Existencias iniciales" })).not.toBeInTheDocument();
    await anadirZumo();
    escribir("Salida, línea 1", "50");
    // Lo caducado no sale solo: hay que elegirlo.
    expect(await screen.findByText(/Existencias: 40 botellas sin incluir lotes caducados/)).toBeInTheDocument();
    escribir("Origen, línea 1", "u1|Z-1");
    escribir("Salida, línea 1", "6");
    expect(screen.queryByText(/Existencias:/)).not.toBeInTheDocument();
    expect(await screen.findAllByText(/13,50/)).toHaveLength(2);
    fireEvent.click(screen.getByText("Registrar"));
    expect(await screen.findByRole("alert")).toHaveTextContent("Selecciona el motivo.");
    escribir("Motivo", "robo");
    fireEvent.click(screen.getByText("Registrar"));
    await waitFor(() => expect(screen.getByRole("alert")).toHaveTextContent("«Robo o extravío» exige una explicación"));
    escribir(/^Observaciones/, "Faltaba una caja");
    fireEvent.click(screen.getByText("Registrar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/documentos", expect.objectContaining({
      tipo: "Salida", almacenId: "a1", motivoId: "robo", fecha: hoyIso(), observaciones: "Faltaba una caja", registrar: true,
      lineas: [{ productoId: "z", cantidad: 6, ubicacionId: "u1", lote: "Z-1", observaciones: null, exacta: true }],
    })));
    // Queda abierto ya registrado, con su número.
    expect(await screen.findByRole("heading", { name: "Salida SAL2026/000001" })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/documentos-almacen/d1");
  });

  it("al contar se elige el sitio, se ve la diferencia y cero es una respuesta", async () => {
    post.mockResolvedValue({ ...DOCUMENTO, estado: "Borrador", numero: null });
    responder({ "/productos/p": PAPEL });
    montar("/documentos-almacen/nuevo?tipo=Regularizacion&productoId=p");
    // Solo está en un sitio: no hace falta elegirlo.
    await waitFor(() => expect(screen.getByLabelText("Ubicación y lote, línea 1")).toHaveValue("u1|"));
    escribir("Existencias reales, línea 1", "0");
    expect(screen.getByText("−10 paquetes")).toBeInTheDocument();
    escribir("Existencias reales, línea 1", "10");
    expect(screen.getByText("Cuadra")).toBeInTheDocument();
    escribir("Existencias reales, línea 1", "0");
    fireEvent.click(screen.getByText("Guardar borrador"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/documentos", expect.objectContaining({
      motivoId: "inventario", registrar: false, lineas: [{ productoId: "p", cantidad: 0, ubicacionId: "u1", lote: null, observaciones: null, exacta: true }],
    })));
  });

  it("dar de baja lo caducado prepara la salida con su motivo; si está en varios almacenes, se elige", async () => {
    const lineas = [{ productoId: "z", codigo: "ZUMO", articulo: "Zumo de naranja", unidad: "botella", cantidad: 6, ubicacionId: "u1", ubicacion: "B-01", lote: "Z-1", caducidad: "2026-12-19" }];
    responder({ "/inventario/documentos/propuesta": [{ almacenId: "a1", almacen: "Central", lineas }, { almacenId: "a2", almacen: "Tienda", lineas }] });
    const router = montar("/documentos-almacen");
    fireEvent.click(await screen.findByText("Dar de baja lotes caducados"));
    fireEvent.click((await screen.findAllByText("Preparar la salida"))[0]);
    await waitFor(() => expect(router.state.location.search).toBe("?tipo=Salida&almacenId=a1&baja=caducado"));
    await waitFor(() => expect(screen.getByLabelText("Origen, línea 1")).toHaveValue("u1|Z-1"));
    await waitFor(() => expect(screen.getByLabelText("Motivo")).toHaveValue("caducado"));
    expect(screen.getByLabelText("Salida, línea 1")).toHaveValue(6);
  });

  it("anular pide el motivo y el documento queda anulado a la vista", async () => {
    post.mockResolvedValue({ ...DOCUMENTO, estado: "Anulado", anuladoEn: "2026-12-21T10:00:00Z", anuladoPorNombre: "Luis", motivoAnulacion: "Era otro lote" });
    montar("/documentos-almacen/d1");
    fireEvent.click(await screen.findByRole("button", { name: "Anular" }));
    const dialogo = within(screen.getByRole("dialog"));
    fireEvent.change(dialogo.getByLabelText("Motivo"), { target: { value: "Era otro lote" } });
    fireEvent.click(dialogo.getByRole("button", { name: "Anular" }));
    expect(await screen.findByText(/por Luis: Era otro lote/)).toBeInTheDocument();
    expect(post).toHaveBeenCalledWith("/inventario/documentos/d1/anular", { motivo: "Era otro lote" });
    expect(screen.queryByRole("button", { name: "Anular" })).not.toBeInTheDocument();
  });

  it("quien solo consulta ve el documento sin poder tocarlo", async () => {
    permisos.gestionar = false;
    responder({ "/inventario/documentos/d1": { ...DOCUMENTO, estado: "Borrador", numero: null } });
    montar("/documentos-almacen/d1");
    expect(await screen.findByRole("heading", { name: "Salida en borrador" })).toBeInTheDocument();
    expect(screen.queryByText("Registrar")).not.toBeInTheDocument();
    expect(screen.queryByText("Duplicar")).not.toBeInTheDocument();
    expect(screen.getByText("Imprimir")).toBeInTheDocument();
  });

  it("los motivos se dan de alta diciendo en qué se usan", async () => {
    post.mockResolvedValue({});
    montar("/motivos-almacen");
    expect(await screen.findByText("Diferencia de inventario")).toBeInTheDocument();
    fireEvent.click(screen.getByText("+ Nuevo motivo"));
    escribir("Código", "feria");
    escribir("Nombre", "Ferias");
    escribir("Clase", "Muestra");
    fireEvent.click(screen.getByLabelText("Consumos internos"));
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/motivos", expect.objectContaining({ codigo: "feria", nombre: "Ferias", clase: "Muestra", paraSalidas: true, paraConsumos: true, paraEntradas: false, activo: true })));
  });

  it("los movimientos llevan a su documento, a su lote y a su artículo", async () => {
    const mov = {
      id: "m1", fecha: "2026-12-20", creadoEn: "2026-12-20T09:05:00Z", tipo: "Salida", productoId: "z", codigo: "ZUMO", articulo: "Zumo de naranja", unidad: "botella", almacenId: "a1", almacen: "Central", ubicacion: "B-01",
      lote: "Z-1", loteId: "lz1", cantidad: -6, costeUnitario: 1.35, importe: -8.1, costeEstimado: true, motivo: "Producto caducado", referencia: "SAL2026/000001", usuario: "Rosa", origenTipo: "DocumentoAlmacen", origenId: "d1", anulado: false, anula: false,
    };
    responder({ "/inventario/movimientos": { movimientos: [mov, { ...mov, id: "m2", tipo: "Venta", referencia: "A-7", origenTipo: "AlbaranVenta", origenId: "x", anulado: true }], hayMas: true } });
    const router = montar("/movimientos-almacen");
    expect(await screen.findByText(/Demasiados resultados/)).toBeInTheDocument();
    // Un albarán no tiene página propia: su número se lee, pero no lleva a ningún sitio.
    expect(screen.queryByRole("button", { name: "A-7" })).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "SAL2026/000001" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/documentos-almacen/d1"));
  });
});

describe("Lo que se envía de las líneas", () => {
  const de = (mas: object) => lineaEscrita({ articulo: { id: "s", nombre: "Báscula", seguimiento: "Serie" }, ...mas });

  it("cada número de serie es una línea, y tienen que cuadrar", () => {
    expect(cuerpoLineas("Entrada", [de({ cantidad: "2", lote: "S1\nS2", coste: "10.5" })]).map((l) => [l.lote, l.cantidad, l.costeUnitario])).toEqual([["S1", 1, 10.5], ["S2", 1, 10.5]]);
    expect(() => cuerpoLineas("Entrada", [de({ cantidad: "3", lote: "S1\nS2" })])).toThrow("entran 3 y hay 2 números de serie");
  });

  it("no confunde los decimales con miles y dice en qué línea falta algo", () => {
    expect(cuerpoLineas("Salida", [de({ cantidad: "1.255" })])[0]).toMatchObject({ cantidad: 1.255, exacta: false });
    expect(() => cuerpoLineas("Salida", [de({ cantidad: "1" }), de({ cantidad: "0" })])).toThrow("Línea 2, Báscula: la cantidad debe ser mayor que cero.");
    expect(() => cuerpoLineas("Regularizacion", [de({ cantidad: "4" })])).toThrow("indica la ubicación o el lote contado");
  });

  it("al hacer otro igual se junta cada artículo y no se copian ni su lote ni su coste", () => {
    const [l] = DOCUMENTO.lineas;
    const copia = lineasCopiadas({ tipo: "Salida", lineas: [l, { ...l, id: "l2", lote: "Z-2", cantidad: 4 }] });
    expect(copia).toHaveLength(1);
    expect(copia[0]).toMatchObject({ cantidad: "10", origen: "", lote: "", coste: "" });
    expect(lineasCopiadas({ tipo: "Regularizacion", lineas: [l] })[0].cantidad).toBe("");
  });
});
