// AL2 en React: la lista de lotes, su ficha, los bloqueos y la trazabilidad.
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), archivo: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import { reservaDePrueba } from "../lib/reservas.fixture";
import { rutaLotes, SIN_FILTROS, vidaQueQueda, type BloqueoLote, type FichaDeLote, type Lote, type TrazabilidadDeLote } from "../lib/fichasLote";
import { Lotes } from "./Lotes";

const lote = (cambio: Partial<Lote> = {}): Lote => ({
  id: "l1", productoId: "p1", referencia: "NAR", articulo: "Naranja", unidad: "kg", codigo: "N-1", caducidad: "2027-01-20", diasParaCaducar: 28, fechaFabricacion: null, fechaAlta: "2026-12-10",
  origen: "Cítricos del Sur · albarán A-77", proveedorId: "pr1", loteProveedor: "CS-900", observaciones: null, situacion: "Servible", bloqueo: null, diasMinimosVida: null, stock: 40, reservado: 0,
  costeUnitario: 0.5, valor: 20, ...cambio,
});
const CUARENTENA: BloqueoLote = {
  id: "b1", tipo: "Cuarentena", motivo: "Análisis de residuos", desde: "2026-12-20", hasta: null, vigente: true, usuario: "Marta", creadoEn: "2026-12-20T09:00:00Z", levantadoEn: null, levantadoPorNombre: null, resultado: null,
};
const PARADO = lote({ id: "l2", codigo: "N-2", situacion: "Cuarentena", bloqueo: CUARENTENA, stock: 10, reservado: 4, valor: 5, loteProveedor: null });
const ficha = (l: Lote, cambio: Partial<FichaDeLote> = {}): FichaDeLote => ({ lote: l, existencias: [], reservas: [], movimientos: [], bloqueos: l.bloqueo ? [l.bloqueo] : [], ...cambio });
const TRAZA: TrazabilidadDeLote = {
  loteId: "l1", articulo: "Naranja", unidad: "kg", lote: "N-1", loteProveedor: "CS-900", origen: null, proveedorId: "pr1", proveedor: "Cítricos del Sur", proveedorTelefono: "950 111 222", proveedorEmail: null,
  balance: { entrado: 100, vendido: 30, usado: 30, otros: 0, queda: 40, sinJustificar: 0 },
  entradas: [{ fecha: "2026-12-10", cantidad: 100, motivo: "Recepción de compra", documento: "AC2026/000001", proveedor: "Cítricos del Sur", suAlbaran: "A-77" }],
  hechoCon: [],
  usadoEn: [{ nivel: 1, productoId: "p2", referencia: "ZUM", articulo: "Zumo", unidad: "l", lote: "Z-1", loteId: "l9", loteProveedor: null, origen: null, cantidad: 15, fecha: "2026-12-12", motivo: "Montaje", documento: "OF2026/0001" }],
  ventas: [
    { fecha: "2026-12-13", articulo: "Naranja", unidad: "kg", lote: "N-1", cantidad: 30, tipoDocumento: "Albaran", documento: "A2026/000004", clienteId: "c1", cliente: "Frutería Lola", direccionEnvio: "Calle Mayor 3" },
    { fecha: "2026-12-14", articulo: "Zumo", unidad: "l", lote: "Z-1", cantidad: 6, tipoDocumento: "Ticket", documento: "T-9", clienteId: null, cliente: "Venta en tienda", direccionEnvio: null },
  ],
  clientes: [
    { clienteId: "c1", cliente: "Frutería Lola", telefono: "950 333 444", email: "lola@ejemplo.es", lleva: [{ articulo: "Naranja", lote: "N-1", cantidad: 30, unidad: "kg" }], documentos: ["Albarán A2026/000004"] },
    { clienteId: null, cliente: "Venta en tienda", telefono: null, email: null, lleva: [{ articulo: "Zumo", lote: "Z-1", cantidad: 6, unidad: "l" }], documentos: ["Ticket T-9"] },
  ],
  queda: [
    { loteId: "l1", productoId: "p1", articulo: "Naranja", unidad: "kg", lote: "N-1", stock: 40, reservado: 5, bloqueo: null },
    { loteId: "l9", productoId: "p2", articulo: "Zumo", unidad: "l", lote: "Z-1", stock: 9, reservado: 0, bloqueo: null },
    { loteId: "l8", productoId: "p2", articulo: "Zumo", unidad: "l", lote: "Z-0", stock: 1, reservado: 0, bloqueo: "Bloqueado" },
  ],
  cortada: false,
};

const responder = (rutas: Record<string, unknown>) => get.mockImplementation((r: string) => Promise.resolve(rutas[r.split("?")[0]] ?? []));
const abrir = (ruta = "/lotes") => render(
  <MemoryRouter initialEntries={[ruta]}><ProveedorToast><Routes>
    <Route path="/lotes/:id?" element={<Lotes />} />
    <Route path="/clientes/:id" element={<p>Ficha del cliente</p>} />
  </Routes></ProveedorToast></MemoryRouter>,
);
const escribir = (etiqueta: string, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });

beforeEach(() => {
  for (const f of [get, post, put, archivo]) f.mockReset();
  permisos.sin = "";
  post.mockResolvedValue({ lotes: 1 });
  responder({
    "/inventario/lotes": { lotes: [lote(), PARADO], hayMas: false },
    "/inventario/lotes/l1": ficha(lote()), "/inventario/lotes/l2": ficha(PARADO),
    "/inventario/lotes/l1/trazabilidad": TRAZA,
  });
});

describe("Los lotes", () => {
  it("los filtros van en la petición", () => {
    expect(rutaLotes(SIN_FILTROS)).toBe("/inventario/lotes");
    expect(rutaLotes({ texto: " nar ", almacenId: "a1", plazo: "30", agotados: true, bloqueados: true }, "2026-12-23"))
      .toBe("/inventario/lotes?texto=nar&almacenId=a1&caducaDesde=2026-12-23&caducaHasta=2027-01-22&agotados=true&bloqueados=true");
    expect(rutaLotes({ ...SIN_FILTROS, plazo: "caducados" }, "2026-12-23")).toBe("/inventario/lotes?caducaHasta=2026-12-22");
  });

  it("dice lo que le queda de vida a cada uno", () => {
    expect([null, 0, 1, 1200, -1, -3].map(vidaQueQueda)).toEqual(["", "Caduca hoy", "Caduca en 1 día", "Caduca en 1200 días", "Caducó hace 1 día", "Caducó hace 3 días"]);
  });

  it("la lista dice qué hay, si se sirve y por qué no, y filtra en el servidor", async () => {
    abrir();
    const fila = (await screen.findByText("N-2")).closest("tr")!;
    expect(within(fila).getByText("En cuarentena")).toBeInTheDocument();
    expect(within(fila).getByText("Análisis de residuos")).toBeInTheDocument();
    expect(within(fila).getByText("10 kg")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Solo bloqueados"));
    await waitFor(() => expect(get).toHaveBeenCalledWith("/inventario/lotes?bloqueados=true"));
  });

  it("se bloquean varios a la vez, solo los que no lo están, y avisa de las reservas", async () => {
    responder({ "/inventario/lotes": { lotes: [lote({ reservado: 5 }), lote({ id: "l3", codigo: "N-3" }), PARADO], hayMas: false } });
    abrir();
    fireEvent.click(await screen.findByLabelText("Seleccionar todos los lotes"));
    fireEvent.click(within(screen.getByRole("toolbar")).getByText("Bloquear"));
    const dialogo = screen.getByRole("dialog", { name: "Bloquear 2 lotes" });
    expect(within(dialogo).getByText("5 kg en reservas: los pedidos afectados perderán la reserva.")).toBeInTheDocument();
    fireEvent.click(within(dialogo).getByText("Bloquear"));
    expect(await within(dialogo).findByText("Indica el motivo.")).toBeInTheDocument();
    escribir("Motivo", " Análisis de residuos ");
    escribir("Último día", "2026-12-30");
    fireEvent.click(within(dialogo).getByText("Bloquear"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/lotes/bloquear", { lotes: ["l1", "l3"], tipo: "Cuarentena", motivo: "Análisis de residuos", hasta: "2026-12-30" }));
    expect(await screen.findByText("2 lotes en cuarentena.")).toBeInTheDocument();
  });

  it("quien solo consulta puede sacar etiquetas, pero no bloquear", async () => {
    permisos.sin = "inventario.gestionar";
    abrir();
    fireEvent.click(await screen.findByLabelText("Seleccionar N-1"));
    const barra = screen.getByRole("toolbar");
    expect(within(barra).queryByText("Bloquear")).toBeNull();
    expect(within(barra).getByText("Etiquetas")).toBeInTheDocument();
  });
});

describe("La ficha de un lote", () => {
  it("corrige sus fechas y el lote del proveedor", async () => {
    put.mockResolvedValue({});
    abrir("/lotes/l1");
    expect(await screen.findByRole("heading", { name: "Lote N-1" })).toBeInTheDocument();
    escribir("Caducidad", "2027-06-05");
    escribir("Observaciones", "Errata del albarán");
    fireEvent.click(screen.getByText("Guardar"));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/inventario/lotes/l1", { caducidad: "2027-06-05", fechaFabricacion: null, loteProveedor: "CS-900", observaciones: "Errata del albarán" }));
    expect(await screen.findByText("Lote guardado.")).toBeInTheDocument();
  });

  it("se levanta la cuarentena con el resultado y queda en su historial", async () => {
    abrir("/lotes/l2?pestana=bloqueos");
    const historial = await screen.findByRole("table", { name: "Bloqueos del lote" });
    expect(historial).toHaveTextContent("Marta");
    expect(historial).toHaveTextContent("Bloqueado");
    fireEvent.click(screen.getByText("Desbloquear"));
    responder({ "/inventario/lotes": { lotes: [], hayMas: false }, "/inventario/lotes/l2": ficha({ ...PARADO, situacion: "Servible", bloqueo: null }, { bloqueos: [{ ...CUARENTENA, vigente: false, levantadoEn: "2026-12-23T10:00:00Z", levantadoPorNombre: "Juan", resultado: "Negativo" }] }) });
    escribir("Resultado o autorización", "Negativo");
    fireEvent.click(within(screen.getByRole("dialog")).getByText("Desbloquear"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/lotes/desbloquear", { lotes: ["l2"], resultado: "Negativo" }));
    await waitFor(() => expect(screen.getByRole("table", { name: "Bloqueos del lote" })).toHaveTextContent("NegativoJuan"));
    // Ya se puede volver a bloquear.
    expect(screen.getByText("Bloquear")).toBeInTheDocument();
  });

  it("dónde está, lo reservado y lo que quedaba tras cada movimiento", async () => {
    responder({
      "/inventario/lotes": { lotes: [lote({ reservado: 4 })], hayMas: false },
      "/inventario/lotes/l1": ficha(lote({ reservado: 4 }), {
        existencias: [{ almacenId: "a1", almacen: "Central", ubicacionId: "u1", ubicacion: "A-01", cantidad: 40, retenido: "la ubicación A-01 está bloqueada" }],
        reservas: [reservaDePrueba({ cantidad: 4, origenTipo: "PedidoVenta", referencia: "P2026/000003", cliente: "Bar Paco", lote: "N-1" })],
        movimientos: [
          { id: "m2", fecha: "2026-12-13", tipo: "Venta", cantidad: -60, queda: 40, almacen: "Central", ubicacion: "A-01", motivo: "Entrega (albarán)", referencia: "A2026/000004" },
          { id: "m1", fecha: "2026-12-10", tipo: "Entrada", cantidad: 100, queda: 100, almacen: "Central", ubicacion: "A-01", motivo: "Recepción de compra", referencia: "Albarán 1" },
        ],
      }),
    });
    abrir("/lotes/l1?pestana=existencias");
    expect(await screen.findByRole("table", { name: "Ubicación" })).toHaveTextContent("CentralA-0140 kgLa ubicación A-01 está bloqueada");
    expect(screen.getByRole("table", { name: "Reservas del lote" })).toHaveTextContent("20/12/2026CentralP2026/000003Bar Paco4 kgVigenteCambiarLiberar");
    fireEvent.click(screen.getByRole("tab", { name: "Movimientos" }));
    expect((await screen.findByText("A2026/000004")).closest("tr")).toHaveTextContent("−6040");
  });

  it("la trazabilidad dice de quién vino, a quién ha llegado y deja bloquear lo que queda", async () => {
    abrir("/lotes/l1?pestana=trazabilidad");
    const clientes = await screen.findByRole("table", { name: "Clientes con entregas" });
    expect(clientes).toHaveTextContent("950 333 444");
    expect(clientes).toHaveTextContent("Sin teléfono ni correo");
    expect(screen.getByText("Entregado a 2 clientes")).toBeInTheDocument();
    expect(screen.getByLabelText("Balance del lote")).toHaveTextContent("100 kg en total30 en ventas30 en fabricación40 en el almacén");
    expect(screen.getByRole("table", { name: "Usado en la fabricación de" })).toHaveTextContent("OF2026/0001");
    fireEvent.click(screen.getByText("Bloquear las existencias"));
    const dialogo = screen.getByRole("dialog", { name: "Bloquear 2 lotes" });
    expect(within(dialogo).getByLabelText("Tipo de bloqueo")).toHaveValue("Retirada");
    expect(within(dialogo).queryByLabelText("Último día")).toBeNull();
    escribir("Motivo", "Alerta sanitaria");
    fireEvent.click(within(dialogo).getByText("Bloquear"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/lotes/bloquear", { lotes: ["l1", "l9"], tipo: "Retirada", motivo: "Alerta sanitaria", hasta: null }));
    expect(await screen.findByText("2 lotes retirados.")).toBeInTheDocument();
    fireEvent.click(within(clientes).getByText("Frutería Lola"));
    expect(await screen.findByText("Ficha del cliente")).toBeInTheDocument();
  });

  it("el informe se descarga", async () => {
    archivo.mockResolvedValue(new Blob(["x"]));
    URL.createObjectURL = vi.fn(() => "blob:x");
    URL.revokeObjectURL = vi.fn();
    abrir("/lotes/l1?pestana=trazabilidad");
    fireEvent.click(await screen.findByText("PDF"));
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/inventario/lotes/l1/trazabilidad.pdf"));
  });
});
