// A7b1: existencias del artículo por almacén, ubicación y lote con sus movimientos, y dónde se guarda por defecto (él o su familia).
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
const sin = vi.hoisted(() => ({ permisos: [] as string[] }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => !sin.permisos.includes(p), token: "t", usuario: null, empresa: { id: "e1", nif: "B1", razonSocial: "Huerta del Sur" } } }));

import { ARTICULO } from "../lib/articulos.fixture";
import { familiaDePrueba } from "../lib/familias.fixture";
import { reservaDePrueba } from "../lib/reservas.fixture";
import { FichaArticulo } from "./FichaArticulo";
import { FichaFamilia } from "./FichaFamilia";

const YOGUR = { ...ARTICULO, id: "y", referencia: "YOG", nombre: "Yogur", clase: "Mercaderia" as const, unidad: "ud", controlarStock: true, seguimiento: "Lote" as const, salidaLotes: "Caducidad" as const, stock: 27, familiaId: "f2" };
const FAMILIAS = [familiaDePrueba({ id: "f1", nombre: "Frío" }), familiaDePrueba({ id: "f2", nombre: "Lácteos", padreId: "f1" })];
const hueco = (ubicacionId: string | null, ubicacion: string | null, lote: string | null, cantidad: number, estado = "Servible", caducidad: string | null = "2027-02-10") =>
  ({ ubicacionId, ubicacion, lote, caducidad, entrada: "2026-12-01", cantidad, estado });
const DISPONIBILIDAD = {
  productoId: "y", fisicoTotal: 27, reservadoTotal: 3, disponibleTotal: 19,
  porAlmacen: [
    { almacenId: "a1", almacenNombre: "Central", fisico: 20, reservado: 3, disponible: 12, noServible: 5, huecos: [hueco("u1", "A-01", "L1", 4), hueco("u2", "A-02", "L1", 2), { ...hueco("u1", "A-01", "L2", 9), apartado: 3 }, hueco("u1", "A-01", "L0", 5, "Caducado", "2026-11-30")] },
    { almacenId: "a2", almacenNombre: "Tienda", fisico: 7, reservado: 0, disponible: 7, noServible: 0, huecos: [hueco(null, null, null, 7, "Servible", null)] },
  ],
};
const RESERVA = reservaDePrueba({ id: "x", productoId: "y", articulo: "Yogur", codigo: "YOG", unidad: "ud", cantidad: 3, origenTipo: "PedidoVenta", referencia: "PV2026/7", cliente: "Bar Paco", lote: "L2" });
const regla = (cambio: object) => ({ id: "r", almacenId: "a1", almacenNombre: "Central", ubicacionId: "u1", ubicacionCodigo: "A-01", ubicacionNombre: null, proveedorId: null, familiaId: null, ...cambio });
const RUTAS: Record<string, unknown> = {
  "/familias": FAMILIAS,
  "/proveedores": [{ id: "v1", nombre: "Lácteos del Norte", activo: true }],
  "/inventario/almacenes": [{ id: "a1", codigo: "CEN", nombre: "Central", activo: true }, { id: "a2", codigo: "TIE", nombre: "Tienda", activo: true }],
  "/inventario/ubicaciones": [{ id: "u1", almacenId: "a1", codigo: "A-01", nombre: "Pasillo A" }, { id: "u2", almacenId: "a1", codigo: "A-02", nombre: null }, { id: "u3", almacenId: "a2", codigo: "LINEAL", nombre: null }],
  "/inventario/disponibilidad/y": DISPONIBILIDAD,
  "/inventario/reservas": { reservas: [RESERVA], hayMas: false },
  "/inventario/prevision/y": { servible: 22, reservadoAMano: 0, porServir: 30, paraFabricar: 0, porRecibir: 5, enFabricacion: 0, enTraspaso: 0, previsto: -3, documentos: [
    { clase: "PedidoCompra", documentoId: "c1", numero: "PC2026/1", fecha: "2026-12-18", tercero: "Lácteos del Norte", almacen: "Central", cantidad: 5, reservado: 0, queda: 27 },
    { clase: "PedidoVenta", documentoId: "v7", numero: "PV2026/7", fecha: "2026-12-20", tercero: "Bar Paco", almacen: null, cantidad: -30, reservado: 3, queda: -3 },
  ] },
  "/inventario/ubicaciones-defecto/productos/y": { propias: [regla({})], heredadas: [regla({ id: "h", almacenId: "a2", almacenNombre: "Tienda", ubicacionId: "u3", ubicacionCodigo: "LINEAL", familiaId: "f1" })] },
  "/inventario/ubicaciones-defecto/familias/f1": { propias: [regla({ id: "g", familiaId: "f1", ubicacionId: "u2", ubicacionCodigo: "A-02" })], heredadas: [] },
  "/productos/y": { ...YOGUR, stock: 25 },
  "/productos/y/stock": [
    { fecha: "2026-12-21T10:00:00Z", dia: "2026-12-20", tipo: "Venta", cantidad: -3, stockResultante: 27, motivo: "Factura", almacen: "Central", ubicacion: "A-01", lote: "L1", referencia: "F2026/9", coste: null },
    { fecha: "2026-12-01T10:00:00Z", dia: "2026-12-01", tipo: "TraspasoEntrada", cantidad: 7, stockResultante: 30, motivo: "Reponer", almacen: "Tienda", ubicacion: null, lote: null, referencia: null, coste: null },
  ],
};

const alCambiar = vi.fn();
const alGuardar = vi.fn();
const montar = (pestana: string, articulo: typeof YOGUR | null = YOGUR) =>
  render(<ProveedorToast><FichaArticulo articulo={articulo as never} pestana={pestana} onCerrar={() => undefined} onGuardado={alGuardar} onCambio={alCambiar} /></ProveedorToast>);
const texto = (e: HTMLElement) => (e.textContent ?? "").replace(/\u00a0/g, " ");
const filas = (tabla: HTMLElement) => within(tabla).getAllByRole("row").slice(1).map((r) => within(r).getAllByRole("cell").map(texto).filter(Boolean).join(" | "));

beforeEach(() => {
  sin.permisos = [];
  for (const f of [get, post, put, del, alCambiar, alGuardar]) f.mockReset();
  get.mockImplementation((r: string) => Promise.resolve(RUTAS[r.split("?")[0]] ?? []));
  post.mockResolvedValue({});
  put.mockImplementation((r: string, cuerpo: object) => Promise.resolve(r === "/productos/y" ? { ...YOGUR, ...cuerpo } : r.startsWith("/familias/") ? { ...FAMILIAS[1], ...cuerpo } : null));
});

describe("Existencias del artículo", () => {
  it("dice cuánto hay en cada almacén, ubicación y lote, lo reservado, lo caducado y sus movimientos", async () => {
    montar("existencias");
    const tabla = await screen.findByRole("table", { name: "Existencias por almacén" });
    expect(filas(tabla)).toEqual([
      "Central | 20 | 3 | 5 | 12",
      "A-01 | L1 | 10/02/2027 | 01/12/2026 | 4 | ReservarEtiquetas",
      "A-02 | L1 | 10/02/2027 | 01/12/2026 | 2 | ReservarEtiquetas",
      "A-01 | L2 | 10/02/2027 | 01/12/2026 | 9 | 3 | ReservarEtiquetas",
      "A-01 | L0 | 30/11/2026Caducado | 01/12/2026 | 5 | Etiquetas",
      "Tienda | 7 | 0 | 0 | 7",
    ]);
    expect(texto(screen.getByLabelText("Existencias en esta empresa"))).toBe("27 ud en existencias3 ud en reservas5 ud no disponibles19 ud para servir−3 ud previsto");
    expect(filas(await screen.findByRole("table", { name: "Reservas del artículo" }))).toEqual(["20/12/2026 | Central | L2 | PV2026/7Bar Paco | 3 ud | Vigente | CambiarLiberar"]);
    expect(filas(screen.getByRole("table", { name: "Documentos pendientes del artículo" }))).toEqual([
      "18/12/2026 | PC2026/1Pedido de compra | Lácteos del Norte | Central | +5 | 27", "20/12/2026 | PV2026/7Pedido de venta | Bar Paco | −30 | 3 | −3",
    ]);
    expect(texto(screen.getByText(/faltarán/))).toBe("22 ud para servir + 5 pendientes de recibir − 30 pedidos por clientes: faltarán 3 ud.");
    expect(await screen.findByText("Factura · F2026/9")).toBeInTheDocument();
    expect(screen.getByText("Traspaso (entrada)")).toBeInTheDocument();
    expect(screen.getByText("Central · A-01")).toBeInTheDocument();
    expect(get).toHaveBeenCalledWith("/productos/y/stock?traspasos=true");
  });

  it("una salida sale de donde toca o del sitio que se elija, y al registrarla se vuelve a leer lo que hay", async () => {
    montar("existencias");
    fireEvent.click(await screen.findByRole("button", { name: "Salida" }));
    const d = within(await screen.findByRole("dialog", { name: "Salida · Yogur" }));
    const origen = await d.findByLabelText("Origen");
    await waitFor(() => expect(within(origen).getAllByRole("option").map(texto)).toEqual([
      "Automático, por caducidad más próxima", "A-01 · lote L1, caduca 10/02/2027: 4 ud", "A-02 · lote L1, caduca 10/02/2027: 2 ud", "A-01 · lote L2, caduca 10/02/2027: 9 ud, 3 en reservas", "A-01 · lote L0, caducó 30/11/2026: 5 ud",
    ]));
    // Lo caducado no sale solo: hay que elegirlo.
    expect(texto(d.getByText(/^Existencias: /))).toBe("Existencias: 15 ud; en reservas, 3 ud.");
    fireEvent.change(d.getByLabelText("Cantidad (ud)"), { target: { value: "2" } });
    fireEvent.click(d.getByText("Registrar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/salida", expect.objectContaining({ productoId: "y", almacenId: "a1", cantidad: 2, repartir: true, lote: null, ubicacionId: null })));
    await waitFor(() => expect(alCambiar).toHaveBeenCalled());
    expect(get.mock.calls.filter(([r]) => r === "/inventario/disponibilidad/y").length).toBeGreaterThanOrEqual(3);

    fireEvent.click(screen.getByRole("button", { name: "Salida" }));
    const otra = within(await screen.findByRole("dialog", { name: "Salida · Yogur" }));
    await waitFor(() => expect(within(otra.getByLabelText("Origen")).getAllByRole("option")).toHaveLength(5));
    fireEvent.change(otra.getByLabelText("Origen"), { target: { value: "u1|L0" } });
    expect(texto(otra.getByText(/^Existencias: /))).toMatch(/^Existencias: 5 ud/);
    fireEvent.change(otra.getByLabelText("Cantidad (ud)"), { target: { value: "5" } });
    fireEvent.change(otra.getByLabelText("Motivo"), { target: { value: "Caducado" } });
    fireEvent.click(otra.getByText("Registrar"));
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/inventario/salida", expect.objectContaining({ repartir: false, lote: "L0", ubicacionId: "u1", motivo: "Caducado" })));
  });

  it("un ajuste cuenta un sitio concreto y dice cuánto sobra o falta, o apunta algo que no estaba", async () => {
    montar("existencias");
    fireEvent.click(await screen.findByRole("button", { name: "Ajuste" }));
    const d = within(await screen.findByRole("dialog", { name: "Ajuste por recuento · Yogur" }));
    await waitFor(() => expect(d.getByLabelText("Cantidad contada")).toHaveValue("u1|L1"));
    fireEvent.change(d.getByLabelText("Cantidad contada"), { target: { value: "u1|L2" } });
    fireEvent.change(d.getByLabelText("Cantidad contada (ud)"), { target: { value: "7" } });
    expect(texto(d.getByText(/^Diferencia: /))).toBe("Diferencia: −2 ud");
    fireEvent.click(d.getByText("Registrar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/ajuste", expect.objectContaining({ lote: "L2", ubicacionId: "u1", cantidad: 7 })));

    fireEvent.click(await screen.findByRole("button", { name: "Ajuste" }));
    const otro = within(await screen.findByRole("dialog", { name: "Ajuste por recuento · Yogur" }));
    await waitFor(() => expect(otro.getByLabelText("Cantidad contada")).toHaveValue("u1|L1"));
    fireEvent.change(otro.getByLabelText("Cantidad contada"), { target: { value: "otro" } });
    fireEvent.change(otro.getByLabelText("Lote"), { target: { value: "L9" } });
    fireEvent.change(otro.getByLabelText("Ubicación"), { target: { value: "u2" } });
    fireEvent.change(otro.getByLabelText("Cantidad contada (ud)"), { target: { value: "1" } });
    fireEvent.click(otro.getByText("Registrar"));
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/inventario/ajuste", expect.objectContaining({ lote: "L9", ubicacionId: "u2", cantidad: 1 })));
  });

  it("un traspaso propone la ubicación habitual del destino y también mueve dentro del almacén", async () => {
    montar("existencias");
    fireEvent.click(await screen.findByRole("button", { name: "Traspaso" }));
    const d = within(await screen.findByRole("dialog", { name: "Traspaso · Yogur" }));
    expect(d.getByLabelText("Almacén destino")).toHaveValue("a2");
    await waitFor(() => expect(d.getByLabelText("A la ubicación")).toHaveDisplayValue("Habitual: LINEAL"));
    fireEvent.change(d.getByLabelText("Almacén destino"), { target: { value: "a1" } });
    expect(d.getByLabelText("A la ubicación")).toHaveDisplayValue("Sin ubicación");
    fireEvent.change(d.getByLabelText("A la ubicación"), { target: { value: "u2" } });
    fireEvent.change(d.getByLabelText("Origen"), { target: { value: "u1|L2" } });
    fireEvent.change(d.getByLabelText("Cantidad (ud)"), { target: { value: "3" } });
    fireEvent.click(d.getByText("Registrar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/traspaso", expect.objectContaining({
      almacenOrigenId: "a1", almacenDestinoId: "a1", ubicacionOrigenId: "u1", ubicacionDestinoId: "u2", lote: "L2", repartir: false, cantidad: 3,
    })));
  });

  it("lo que hay en un almacén bloqueado no se sirve, pero se puede llevar a otro eligiendo de dónde sale", async () => {
    const motivo = "el almacén Central está bloqueado (obras)";
    get.mockImplementation((r: string) => Promise.resolve(r === "/inventario/almacenes"
      ? [{ id: "a1", codigo: "CEN", nombre: "Central", activo: true, bloqueado: true }, { id: "a2", codigo: "TIE", nombre: "Tienda", activo: true, esPrincipal: true }, { id: "a3", codigo: "V", nombre: "Viejo", activo: false }]
      : r === "/inventario/disponibilidad/y"
        ? { ...DISPONIBILIDAD, porAlmacen: [{ ...DISPONIBILIDAD.porAlmacen[0], disponible: 0, noServible: 20, huecos: [{ ...hueco("u1", "A-01", "L1", 20, "Retenido"), retenido: motivo }] }] }
        : RUTAS[r.split("?")[0]] ?? []));
    montar("existencias");
    expect(await screen.findByTitle(motivo)).toHaveTextContent("Bloqueado");
    fireEvent.click(await screen.findByRole("button", { name: "Traspaso" }));
    const d = within(await screen.findByRole("dialog", { name: "Traspaso · Yogur" }));
    await waitFor(() => expect(d.getByLabelText("Origen")).toHaveValue("u1|L1"));
    expect(within(d.getByLabelText("Desde el almacén")).getAllByRole("option").map(texto)).toEqual(["Central (bloqueado)", "Tienda"]);
    fireEvent.click(d.getByRole("button", { name: "Cancelar" }));
    // Una entrada empieza en el principal: en el bloqueado no se puede.
    fireEvent.click(screen.getByRole("button", { name: "Entrada" }));
    const e = within(await screen.findByRole("dialog", { name: "Entrada · Yogur" }));
    expect(within(e.getByLabelText("Almacén")).getAllByRole("option").map(texto)).toEqual(["Tienda"]);
  });

  it("sin permiso para mover el almacén solo se consulta, y sin verlo, solo sus movimientos", async () => {
    sin.permisos = ["inventario.gestionar"];
    const { unmount } = montar("existencias");
    await screen.findByRole("table", { name: "Existencias por almacén" });
    expect(screen.queryByRole("button", { name: "Entrada" })).toBeNull();
    unmount();

    sin.permisos = ["inventario.gestionar", "inventario.leer"];
    get.mockClear();
    montar("existencias");
    expect(await screen.findByText("Factura · F2026/9")).toBeInTheDocument();
    expect(texto(screen.getByLabelText("Existencias en esta empresa"))).toBe("27 ud en existencias");
    expect(get.mock.calls.some(([r]) => String(r).startsWith("/inventario/"))).toBe(false);
  });
});

describe("Dónde se guarda por defecto", () => {
  it("enseña lo suyo y lo de su familia, y guarda las ubicaciones con la ficha", async () => {
    montar("almacen");
    const tabla = await screen.findByRole("table", { name: "Ubicaciones por defecto" });
    await waitFor(() => expect(tabla).toHaveTextContent("LINEALDe la familia Frío"));
    fireEvent.click(screen.getByRole("button", { name: "+ Añadir ubicación" }));
    // Propone el primer almacén que aún no la tiene; la suya tapa la heredada.
    expect(screen.getByLabelText("Almacén de la ubicación 2")).toHaveValue("a2");
    expect(tabla).not.toHaveTextContent("De la familia");
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    expect(await screen.findByText("Selecciona la ubicación de Tienda, o quita la línea.")).toBeInTheDocument();
    expect(put).not.toHaveBeenCalled();

    fireEvent.change(screen.getByLabelText("Almacén de la ubicación 2"), { target: { value: "a1" } });
    fireEvent.change(screen.getByLabelText("Ubicación 2"), { target: { value: "u2" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    expect(await screen.findByText("Ubicación duplicada para Central. Elimina una.")).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Proveedor de la ubicación 2"), { target: { value: "v1" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/inventario/ubicaciones-defecto/productos/y", {
      reglas: [{ almacenId: "a1", ubicacionId: "u1", proveedorId: null }, { almacenId: "a1", ubicacionId: "u2", proveedorId: "v1" }],
    }));
    await waitFor(() => expect(alGuardar).toHaveBeenCalled());
  });

  it("con otra familia se ve lo que se hereda de ella", async () => {
    montar("almacen");
    await screen.findByRole("table", { name: "Ubicaciones por defecto" });
    fireEvent.click(screen.getByRole("tab", { name: "Datos" }));
    fireEvent.change(await screen.findByLabelText("Familia"), { target: { value: "f1" } });
    fireEvent.click(screen.getByRole("tab", { name: "Almacén" }));
    // La de la familia es del mismo almacén que la suya: al quitar la suya, manda la otra.
    fireEvent.click(await screen.findByRole("button", { name: "Quitar la ubicación 1" }));
    await waitFor(() => expect(filas(screen.getByRole("table", { name: "Ubicaciones por defecto" }))).toEqual(["Central | A-02De la familia Frío | Cualquiera"]));
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/inventario/ubicaciones-defecto/productos/y", { reglas: [] }));
  });

  it("si no cambian, guardar la ficha no las toca", async () => {
    montar("almacen");
    await screen.findByRole("table", { name: "Ubicaciones por defecto" });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(alGuardar).toHaveBeenCalled());
    expect(put.mock.calls.some(([r]) => String(r).startsWith("/inventario/"))).toBe(false);
  });

  it("si no se han podido leer, no se guardan encima", async () => {
    get.mockImplementation((r: string) => (r.startsWith("/inventario/ubicaciones-defecto/") ? Promise.reject(new Error("sin red")) : Promise.resolve(RUTAS[r.split("?")[0]] ?? [])));
    montar("almacen");
    expect(await screen.findByText(/No se han podido leer las ubicaciones/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(alGuardar).toHaveBeenCalled());
    expect(put.mock.calls.some(([r]) => String(r).startsWith("/inventario/"))).toBe(false);
  });

  it("la familia dice dónde se guardan sus artículos y lo que hereda de la de encima", async () => {
    render(<ProveedorToast><FichaFamilia familia={FAMILIAS[1]} pestana="almacen" onCerrar={() => undefined} onGuardado={alGuardar} onCambio={alCambiar} /></ProveedorToast>);
    get.mockClear();
    fireEvent.click(await screen.findByRole("button", { name: "+ Añadir ubicación" }));
    fireEvent.change(screen.getByLabelText("Ubicación 1"), { target: { value: "u1" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/inventario/ubicaciones-defecto/familias/f2", { reglas: [{ almacenId: "a1", ubicacionId: "u1", proveedorId: null }] }));
  });
});
