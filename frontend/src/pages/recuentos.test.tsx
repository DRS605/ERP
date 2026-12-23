// AL6: los recuentos: qué se elige para contar, contar con el teclado y con el lector, lo que aparece, revisar lo que no cuadra y regularizar.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
const descargar = vi.hoisted(() => vi.fn(() => Promise.resolve()));
vi.mock("../lib/listadoTerceros", async (original) => ({ ...(await original<object>()), descargarListado: descargar }));
const sin = vi.hoisted(() => ({ permisos: [] as string[] }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => !sin.permisos.includes(p), token: "t", usuario: null, empresa: null } }));

import { hoyIso, masDias } from "../lib/hoy";
import { contado, diferencia, lineaLeida, porGuardar, textoAlcance, type LineaRecuento, type Recuento } from "../lib/recuentos";
import { Recuentos } from "./Recuentos";

const ALMACENES = [{ id: "a1", codigo: "CEN", nombre: "Central", activo: true, esPrincipal: true }, { id: "a2", codigo: "TIE", nombre: "Tienda", activo: true }];
const linea = (id: string, x: Partial<LineaRecuento> = {}): LineaRecuento => ({
  id, orden: 1, productoId: "p1", codigo: "NAR", articulo: "Naranja", unidad: "kg", ubicacionId: null, ubicacionCodigo: "A-01", zona: null, lote: null, caducidad: null, trazabilidad: "Ninguna", stockTeorico: 10,
  stockActual: 10, cantidadContada: null, contada: false, diferencia: 0, conteoAnterior: null, anadida: false, contadoPorNombre: null, contadoEn: null, observaciones: null, costeUnitario: 2, importe: 0, ...x,
});
const recuento = (x: Partial<Recuento> = {}): Recuento => {
  const detalle = x.detalle ?? [linea("l1"), linea("l2", { ubicacionCodigo: "A-02", stockTeorico: 4, stockActual: 3 }), linea("l3", { productoId: "p2", codigo: "ZUM", articulo: "Zumo", unidad: "botella", lote: "V", trazabilidad: "Lote", stockTeorico: 6, stockActual: 6 })];
  return {
    id: "r1", numero: "REC2026/000001", almacenId: "a1", almacenNombre: "Central", descripcion: "Anual", alcance: "Fruta", fecha: hoyIso(), estado: "Abierto", ciego: false, almacenEnMarcha: false, sinVerTeorico: false,
    creadoPorNombre: "Ana", creadoEn: "2026-12-20T09:00:00Z", aplicadoPorNombre: null, aplicadoEn: null, sinContarACero: false, regularizacionId: null, regularizacionNumero: null, regularizacionAnulada: false,
    lineas: detalle.length, contadas: detalle.filter((l) => l.contada).length, conDiferencia: detalle.filter((l) => l.diferencia !== 0).length, diferenciaNeta: 0, falta: 0, sobra: 0, ...x, detalle,
  };
};
const REVISAR = () => recuento({
  estado: "Contado", falta: 6, sobra: 0,
  detalle: [linea("l1", { cantidadContada: 7, contada: true, diferencia: -3, importe: -6, conteoAnterior: 8, contadoPorNombre: "Luis" }), linea("l2", { ubicacionCodigo: "A-02", cantidadContada: 10, contada: true }), linea("l3", { articulo: "Zumo", stockTeorico: 6 })],
});
let rutas: Record<string, unknown>;
let lecturas: Record<string, object>;
let lugar: ReturnType<typeof createMemoryRouter>;

function abrir(ruta: string) {
  lugar = createMemoryRouter([{ path: "/recuentos/:id?", element: <Recuentos /> }, { path: "*", element: <p>Otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={lugar} /></ProveedorToast>);
}
const texto = (e: HTMLElement) => (e.textContent ?? "").replace(/\u00a0/g, " ");
const filas = (tabla?: HTMLElement) => within(tabla ?? document.body).getAllByRole("row").slice(1).map((r) => within(r).getAllByRole("cell").map(texto).filter(Boolean).join(" | "));
const escribir = (etiqueta: string, value: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value } });
const pulsar = (nombre: string | RegExp) => fireEvent.click(screen.getByRole("button", { name: nombre }));
const valor = (etiqueta: string) => (screen.getByLabelText(etiqueta) as HTMLInputElement).value;
function leer(codigo: string) {
  const campo = screen.getByLabelText("Código de artículo o de ubicación");
  fireEvent.change(campo, { target: { value: codigo } });
  fireEvent.keyDown(campo, { key: "Enter" });
}
const leido = (productoId: string, nombre: string, cantidad: number, x = {}) => ({ producto: { id: productoId, nombre, unidad: "kg", seguimiento: "Ninguno" }, codigo: "", unidad: "kg", factor: 1, cantidad, lote: null, caducidad: null, ...x });

beforeEach(() => {
  sin.permisos = [];
  for (const f of [get, post, put, del, descargar]) f.mockReset();
  descargar.mockResolvedValue(undefined);
  const abierto = recuento();
  rutas = {
    "/inventario/almacenes": ALMACENES, "/inventario/recuentos/r1": abierto, "/familias": [{ id: "f1", nombre: "Cítricos", rutaCompleta: "Fruta › Cítricos" }],
    "/inventario/recuentos": [{ ...abierto, detalle: undefined }, { ...recuento({ id: "r2", numero: "REC2026/000002", descripcion: null, alcance: null, estado: "Aplicado", falta: 9, sobra: 2.5, almacenNombre: "Tienda" }), contadas: 3, conDiferencia: 2 }],
    "/inventario/ubicaciones": [{ id: "u1", almacenId: "a1", codigo: "A-01", nombre: null, zona: "Seco" }, { id: "u2", almacenId: "a1", codigo: "A-02", nombre: null, zona: "Frío" }],
    "/productos/buscar": { elementos: [{ id: "p1", referencia: "NAR", nombre: "Naranja", unidad: "kg" }] },
  };
  lecturas = {};
  get.mockImplementation((r: string) => {
    const [ruta, consulta] = r.split("?");
    if (ruta === "/productos/por-codigo") {
      const l = lecturas[new URLSearchParams(consulta).get("codigo") ?? ""];
      return l ? Promise.resolve(l) : Promise.reject(new Error("Ningún artículo tiene ese código."));
    }
    return Promise.resolve(rutas[ruta] ?? []);
  });
  post.mockImplementation((r: string) => Promise.resolve(r.endsWith("/calcular") ? { lineas: 12, articulos: 9, ubicaciones: 4, nuncaContados: 2, alcance: null } : recuento()));
  put.mockImplementation((_: string, c: { lineas: { lineaId: string; cantidad: number | null; observaciones: string | null }[] }) => {
    const antes = rutas["/inventario/recuentos/r1"] as Recuento;
    const detalle = antes.detalle!.map((l) => {
      const n = c.lineas.find((x) => x.lineaId === l.id);
      return n ? { ...l, cantidadContada: n.cantidad, contada: n.cantidad !== null, diferencia: n.cantidad === null ? 0 : n.cantidad - (l.stockTeorico ?? 0), observaciones: n.observaciones } : l;
    });
    rutas["/inventario/recuentos/r1"] = { ...antes, detalle, contadas: detalle.filter((l) => l.contada).length };
    return Promise.resolve(rutas["/inventario/recuentos/r1"]);
  });
});

describe("Lista de recuentos", () => {
  it("dice qué se cuenta, por dónde va y lo que faltó y sobró, y se filtra", async () => {
    abrir("/recuentos");
    await screen.findByText("REC2026/000001");
    const hoy = hoyIso().split("-").reverse().join("/");
    expect(filas()).toEqual([
      `${hoy} | REC2026/000001 | Central | AnualFruta | Contando | 0 de 3 | 0 | Ana`,
      `${hoy} | REC2026/000002 | Tienda | Todo el almacén | Regularizado | 3 de 3 | 2 | 9,00 € | 2,50 € | Ana`,
      "Totales | 9,00 € | 2,50 €",
    ]);
    escribir("Estado", "Aplicado");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/inventario/recuentos?estado=Aplicado"));
    fireEvent.click(await screen.findByText("REC2026/000001"));
    expect(await screen.findByRole("heading", { name: "Recuento REC2026/000001" })).toBeInTheDocument();
    expect(lugar.state.location.pathname).toBe("/recuentos/r1");
  });

  it("antes de abrir uno dice cuánto sale con lo que se elige", async () => {
    abrir("/recuentos");
    await waitFor(() => expect(screen.getByRole("button", { name: "+ Nuevo recuento" })).toBeEnabled());
    pulsar("+ Nuevo recuento");
    expect(await screen.findByText("Salen 12 líneas de 9 artículos en 4 ubicaciones. 2 no se han contado nunca.")).toBeInTheDocument();
    await screen.findByRole("option", { name: "Seco" });
    escribir("Zona", "Seco");
    escribir("Desde la ubicación", "A-01");
    escribir("Familias", "f1");
    escribir("Cuántos artículos, los que hace más que no se cuentan", "20");
    fireEvent.click(screen.getByLabelText(/^A ciegas/));
    fireEvent.click(screen.getByLabelText(/^Con el almacén trabajando/));
    const elegido = { almacenId: "a1", zona: "Seco", ubicacionDesde: "A-01", ubicacionHasta: null, familias: ["f1"], articulos: [], cuantos: 20, ciego: true, almacenEnMarcha: true };
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/inventario/recuentos/calcular", expect.objectContaining(elegido)));

    // De un día pasado no se compara con lo que hay al anotar.
    escribir("Existencias del día", masDias(hoyIso(), -3));
    expect(screen.queryByLabelText(/^Con el almacén trabajando/)).toBeNull();
    pulsar("Abrir");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/recuentos", expect.objectContaining({ ...elegido, almacenEnMarcha: false, fecha: masDias(hoyIso(), -3) })));
    expect(await screen.findByRole("heading", { name: "Recuento REC2026/000001" })).toBeInTheDocument();
  });
});

describe("Contar", () => {
  it("se escribe línea a línea, Intro baja a la siguiente y solo se manda lo que cambia", async () => {
    abrir("/recuentos/r1");
    const tabla = await screen.findByRole("table", { name: "Líneas del recuento" });
    expect(filas(tabla)[1]).toBe("A-02 | NaranjaNAR | 4 kgahora 3");
    const primero = screen.getByLabelText("Contado Naranja, A-01");
    primero.focus();
    escribir("Contado Naranja, A-01", "8");
    fireEvent.keyDown(primero, { key: "Enter" });
    expect(document.activeElement).toBe(screen.getByLabelText("Contado Naranja, A-02"));
    expect(filas(tabla)[0]).toContain("-2 kg");
    expect(screen.getByText("0 de 3 contadas · 1 sin guardar")).toBeInTheDocument();
    escribir("Observaciones Zumo, A-01 · lote V", "Rota una");

    pulsar(/Guardar conteo/);
    await waitFor(() => expect(put).toHaveBeenCalledWith("/inventario/recuentos/r1/conteo", { lineas: [{ lineaId: "l1", cantidad: 8, observaciones: null }, { lineaId: "l3", cantidad: null, observaciones: "Rota una" }] }));
    expect(await screen.findByText("1 de 3 contadas")).toBeInTheDocument();
    pulsar("Sin contar");
    expect(filas(tabla)).toHaveLength(2);

    // Una cantidad negativa no se manda.
    escribir("Contado Naranja, A-02", "-1");
    pulsar(/Guardar conteo/);
    expect(await screen.findByRole("alert")).toHaveTextContent("Lo contado de NAR no puede ser menos que cero.");
    expect(put).toHaveBeenCalledTimes(1);
  });

  it("con el lector: la ubicación dice dónde se está, cada lectura suma y lo que no estaba se añade", async () => {
    Object.assign(lecturas, { NAR: leido("p1", "Naranja", 2), OTRO: leido("p9", "Queso", 1, { lote: "Q-7", caducidad: "2027-03-01", producto: { id: "p9", nombre: "Queso", unidad: "pieza", seguimiento: "Lote" } }) });
    abrir("/recuentos/r1");
    await screen.findByRole("table", { name: "Líneas del recuento" });
    leer("NAR");
    expect(await screen.findByRole("alert")).toHaveTextContent("Naranja: Está en varias ubicaciones: elige en cuál estás.");
    leer("a-02");
    expect(await screen.findByText("Contando en A-02.")).toBeInTheDocument();
    leer("NAR");
    await waitFor(() => expect(valor("Contado Naranja, A-02")).toBe("2"));
    leer("NAR");
    await waitFor(() => expect(valor("Contado Naranja, A-02")).toBe("4"));

    leer("OTRO");
    const d = within(await screen.findByRole("dialog", { name: "Añadir algo que ha aparecido" }));
    expect(d.getByText("Queso")).toBeInTheDocument();
    await waitFor(() => expect((d.getByLabelText("Ubicación") as HTMLSelectElement).value).toBe("u2"));
    fireEvent.click(d.getByRole("button", { name: "Añadir" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/recuentos/r1/lineas", { productoId: "p9", cantidad: 1, ubicacionId: "u2", lote: "Q-7", caducidad: "2027-03-01", observaciones: null }));
    // Lo que se llevaba escrito sigue ahí.
    expect(await screen.findByText(/1 sin guardar/)).toBeInTheDocument();
  });

  it("a ciegas no se ve lo que dice el programa, y al terminar se guarda y se revisa", async () => {
    const ciego = recuento({ ciego: true, sinVerTeorico: true, detalle: [linea("l1", { stockTeorico: null, stockActual: null, costeUnitario: null, importe: null })] });
    rutas["/inventario/recuentos/r1"] = ciego;
    post.mockResolvedValue(REVISAR());
    abrir("/recuentos/r1");
    const tabla = await screen.findByRole("table", { name: "Líneas del recuento" });
    expect(within(tabla).getAllByRole("columnheader").map(texto)).toEqual(["Ubicación", "Artículo", "Contado", "Observaciones"]);
    expect(screen.queryByRole("button", { name: "Lo que no cuadra" })).toBeNull();
    fireEvent.click(screen.getByRole("tab", { name: "Lo que no cuadra" }));
    expect(screen.getByText(/Se cuenta a ciegas/)).toBeInTheDocument();
    pulsar("Hoja para contar");
    expect(screen.queryByLabelText("Con lo que dice el programa")).toBeNull();
    pulsar("Imprimir");
    await waitFor(() => expect(descargar).toHaveBeenCalledWith("/inventario/recuentos/r1/hoja.pdf?teorico=false&pendientes=false", "hoja-REC2026-000001.pdf"));
    fireEvent.click(screen.getByRole("tab", { name: "Contar" }));
    escribir("Contado Naranja, A-01", "7");
    pulsar("He terminado de contar");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/recuentos/r1/contado", undefined));
    expect(put).toHaveBeenCalled();
    expect(await screen.findByRole("table", { name: "Lo que no cuadra" })).toBeInTheDocument();
  });

  it("cerrar con algo escrito lo guarda antes", async () => {
    abrir("/recuentos/r1");
    await screen.findByRole("table", { name: "Líneas del recuento" });
    escribir("Contado Naranja, A-01", "10");
    pulsar("Cerrar");
    await waitFor(() => expect(lugar.state.location.pathname).toBe("/recuentos"));
    expect(put).toHaveBeenCalledTimes(1);
  });
});

describe("Revisar y regularizar", () => {
  it("se manda contar otra vez lo que no convence", async () => {
    rutas["/inventario/recuentos/r1"] = REVISAR();
    abrir("/recuentos/r1");
    const tabla = await screen.findByRole("table", { name: "Lo que no cuadra" });
    expect(filas(tabla)).toEqual(["NaranjaNAR | A-01 | 10 kg | 7 kgantes 8 | -3 kg | −6,00 € | Luis"]);
    fireEvent.click(screen.getByLabelText("Contar otra vez Naranja, A-01"));
    pulsar("Contar otra vez la marcada");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/recuentos/r1/reabrir", { lineas: ["l1"] }));
  });

  it("al regularizar dice lo que va a pasar y qué se hace con lo que no se ha contado", async () => {
    rutas["/inventario/recuentos/r1"] = REVISAR();
    abrir("/recuentos/r1");
    await screen.findByRole("table", { name: "Lo que no cuadra" });
    pulsar("Regularizar");
    const d = within(await screen.findByRole("alertdialog", { name: "Regularizar las existencias" }));
    expect(texto(d.getByText(/Se corrige una línea/))).toMatch(/Se corrige una línea: faltan 6,00 € y sobran 0,00 €. Se hace con fecha de hoy.*Hay una línea sin contar. Se quedan como están./);
    fireEvent.click(d.getByLabelText(/^Lo que no se ha contado no está/));
    post.mockResolvedValue({ ...REVISAR(), estado: "Aplicado", aplicadoEn: "2026-12-20T12:00:00Z", regularizacionId: "d1", regularizacionNumero: "REG2026/000004" });
    fireEvent.click(d.getByRole("button", { name: "Regularizar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/recuentos/r1/aplicar", { sinContarACero: true }));
    fireEvent.click(await screen.findByRole("tab", { name: "Datos" }));
    pulsar("REG2026/000004");
    await waitFor(() => expect(lugar.state.location.pathname).toBe("/documentos-almacen/d1"));
  });

  it("quien solo puede consultar no cuenta ni regulariza", async () => {
    sin.permisos = ["inventario.gestionar"];
    abrir("/recuentos/r1");
    await screen.findByRole("table", { name: "Líneas del recuento" });
    expect(screen.queryByLabelText("Contado Naranja, A-01")).toBeNull();
    for (const boton of [/Guardar/, /terminado/, "Anular"]) expect(screen.queryByRole("button", { name: boton })).toBeNull();
    expect(screen.getByRole("button", { name: "Hoja para contar" })).toBeInTheDocument();
  });
});

describe("Reglas", () => {
  it("lo escrito manda sobre lo guardado, y borrar lo contado también es un cambio", () => {
    const l = linea("l1", { cantidadContada: 8, contada: true, diferencia: -2 });
    expect([contado(l), contado(l, { cantidad: "9" }), contado(l, { cantidad: "" })]).toEqual([8, 9, null]);
    expect([diferencia(l), diferencia(l, { cantidad: "10.1" }), diferencia(l, { cantidad: "" }), diferencia(linea("x", { stockTeorico: null, cantidadContada: 1 }))]).toEqual([-2, 0.1, null, null]);
    expect(porGuardar([l], { l1: { cantidad: "" } })).toEqual([{ lineaId: "l1", cantidad: null, observaciones: null, codigo: "NAR" }]);
    expect(porGuardar([l], { l1: { cantidad: "8", observaciones: " " } })).toEqual([]);
  });

  it("una lectura se apunta en su lote, o dice por qué no se sabe", () => {
    const lineas = [linea("a", { lote: "L1" }), linea("b", { lote: "L2" }), linea("c", { productoId: "p2", ubicacionCodigo: null })];
    expect(lineaLeida(lineas, "p1", "L2", "")).toMatchObject({ id: "b" });
    expect(lineaLeida(lineas, "p1", null, "")).toBe("Tiene varios lotes: anota el suyo a mano.");
    expect(lineaLeida(lineas, "p1", "L9", "")).toBeNull();
    expect(lineaLeida(lineas, "p2", null, "A-01")).toBeNull();
  });

  it("lo que sale se dice en singular y en plural", () => {
    expect(textoAlcance({ lineas: 1, articulos: 1, ubicaciones: 0, nuncaContados: 1, alcance: null })).toBe("Sale 1 línea de 1 artículo. No se ha contado nunca.");
    expect(textoAlcance({ lineas: 5, articulos: 3, ubicaciones: 1, nuncaContados: 0, alcance: null })).toBe("Salen 5 líneas de 3 artículos en 1 ubicación.");
    expect(textoAlcance({ lineas: 0, articulos: 0, ubicaciones: 0, nuncaContados: 0, alcance: null })).toBe("No hay nada que contar con lo elegido.");
  });
});
