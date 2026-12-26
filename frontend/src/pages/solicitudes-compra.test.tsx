import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";

const { get, post, put, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), archivo: vi.fn(), permisos: { solo: null as string[] | null } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => !permisos.solo || permisos.solo.includes(p), token: "t", usuario: { nombre: "Ana" }, empresa: null } }));

import { solicitudAprobacion } from "../lib/aprobaciones.fixture";
import { enListaDeSolicitudes, lineaPorPedir, lineaSolicitud, solicitudCompra } from "../lib/solicitudesCompra.fixture";
import type { SolicitudCompra } from "../lib/solicitudesCompra";
import { ProveedorToast } from "../lib/toast";
import { SolicitudesCompra } from "./SolicitudesCompra";

const PAPEL = { id: "p1", referencia: "PA-80", nombre: "Papel A4", unidad: "paquete", unidadCompra: "caja", factorCompra: 5, unidades: [], precioCompra: 4, proveedorHabitualId: "pr4", activo: true, codigoIva: "IVA21" };
const NORTE = { id: "pr4", codigo: "4", nombre: "Cartonajes Norte SL", activo: true };
const PROPUESTA = { referencia: "", unidad: "caja", factor: 5, precio: 20, descuento: 10, descuento2: 0, precioNeto: 18, origen: "Proveedor", unidadPedido: "caja", cantidadMinima: 0, multiplo: 0 };
const PARCIAL = solicitudCompra({
  id: "s2", numero: "SC2026/00002", situacion: "PedidaParcial", solicitante: "Luis", urgente: true, fechaNecesaria: "2026-12-10", total: 45, decididaPor: "Ana", decididaEn: "2026-12-02T10:00:00Z",
  lineas: [
    lineaSolicitud("l1", "Guantes", { cantidad: 10, unidad: "par", precioEstimado: 1.5, importe: 15, pedida: 4, pendiente: 6, pedidos: [{ id: "pc1", numero: "PC2026/00007", situacion: "Confirmado", proveedor: "Safe SL", cantidad: 4, recibida: 0, prevista: "2026-12-09" }] }),
    lineaSolicitud("l2", "Cascos", { cantidad: 2, precioEstimado: 15, importe: 30, pendiente: 0, cerrada: 2, motivoCerrada: "Hay en el almacén" }),
  ],
});

let rutas: Record<string, unknown>;
const de = (...solicitudes: SolicitudCompra[]) => ({
  "/compras/solicitudes/lista": { solicitudes: solicitudes.map(enListaDeSolicitudes), hayMas: false }, ...Object.fromEntries(solicitudes.map((s) => [`/compras/solicitudes/${s.id}`, s])),
});
function montar(ruta: string) {
  const router = createMemoryRouter([{ path: "/solicitudes-compra/:id?", element: <SolicitudesCompra /> }, { path: "*", element: <p>Otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const donde = (router: ReturnType<typeof montar>) => router.state.location.pathname + router.state.location.search;
const pulsar = (nombre: string | RegExp) => fireEvent.click(screen.getByRole("button", { name: nombre }));
const escribir = (etiqueta: string, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const valor = (etiqueta: string) => (screen.getByLabelText(etiqueta) as HTMLInputElement).value;

beforeEach(() => {
  permisos.solo = null;
  rutas = {
    ...de(solicitudCompra(), PARCIAL), "/compras/solicitudes/opciones": { centros: [{ id: "c1", codigo: "TA", nombre: "Taller" }], almacenes: [{ id: "a1", codigo: "1", nombre: "Central" }, { id: "a2", codigo: "2", nombre: "Muelle" }] },
    "/productos/buscar": { elementos: [PAPEL], total: 1 }, "/productos/p1": PAPEL, "/proveedores/pr4": NORTE, "/proveedores/buscar": { elementos: [NORTE] }, "/compras/precio": PROPUESTA,
  };
  for (const f of [get, post, put, archivo]) f.mockReset();
  archivo.mockResolvedValue(new Blob());
  get.mockImplementation((ruta: string) => Promise.resolve(rutas[ruta.split("?")[0]] ?? []));
});

describe("Solicitudes de compra", () => {
  it("la lista dice para cuándo son, su situación y en qué pedidos están, y se filtra en el servidor", async () => {
    const router = montar("/solicitudes-compra");
    const fila = (await screen.findByText("SC2026/00002")).closest("tr")!;
    expect(within(fila).getByText("Pedida en parte")).toBeInTheDocument();
    expect(within(fila).getByText("Urgente")).toBeInTheDocument();
    expect(within(fila).getByText("PC2026/00007")).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Situación"), { target: { value: "Pendientes" } });
    fireEvent.click(screen.getByLabelText("Urgentes"));
    await waitFor(() => expect(get).toHaveBeenCalledWith("/compras/solicitudes/lista?urgentes=true&pendientes=true"));
    expect(donde(router)).toBe("/solicitudes-compra?situacion=Pendientes&urgentes=true");
  });

  it("una nueva trae la unidad, el proveedor habitual y su precio neto, y al enviarla dice cómo queda", async () => {
    const hecha = solicitudCompra({ id: "s9", numero: "SC2026/00009", situacion: "PendienteAprobacion" });
    rutas["/compras/solicitudes/s9"] = hecha;
    post.mockResolvedValue(hecha);
    const router = montar("/solicitudes-compra/nuevo");
    pulsar("Enviar solicitud");
    expect(await screen.findByText("La solicitud no tiene líneas.")).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Añadir un artículo"), { target: { value: "papel" } });
    fireEvent.mouseDown(await screen.findByRole("option", { name: /Papel A4/ }));
    await waitFor(() => expect(valor("Precio estimado de Papel A4")).toBe("18"));
    await waitFor(() => expect(valor("Proveedor sugerido de Papel A4")).toBe("Cartonajes Norte SL"));
    escribir("Cantidad de Papel A4", "3");
    pulsar("Línea sin artículo");
    escribir("Descripción de la línea 2", "Reparación de la puerta");
    escribir("Proveedor sugerido de Reparación de la puerta", "Cerrajería Ruiz");
    pulsar("Urgente");
    await screen.findByRole("option", { name: "TA · Taller" });
    escribir("Centro de coste", "c1");
    escribir("Justificación", "Sin existencias");
    await waitFor(() => expect(get.mock.calls.some(([r]) => String(r).startsWith("/compras/precio?") && String(r).includes("cantidad=3"))).toBe(true));
    pulsar("Enviar solicitud");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/solicitudes", expect.objectContaining({
      enviar: true, urgente: true, centroCosteId: "c1", justificacion: "Sin existencias",
      lineas: [
        expect.objectContaining({ productoId: "p1", cantidad: 3, unidad: "caja", precioEstimado: 18, proveedorId: "pr4", proveedorTexto: null }),
        expect.objectContaining({ productoId: null, descripcion: "Reparación de la puerta", precioEstimado: null, proveedorId: null, proveedorTexto: "Cerrajería Ruiz" }),
      ],
    })));
    expect(await screen.findByText("Solicitud SC2026/00009 enviada, pendiente de aprobación.")).toBeInTheDocument();
    await waitFor(() => expect(donde(router)).toBe("/solicitudes-compra/s9"));
  });

  it("quien solo solicita ve las suyas, describe lo que necesita y no aprueba ni pide", async () => {
    permisos.solo = ["compra.solicitar"];
    rutas = { ...rutas, ...de(solicitudCompra({ situacion: "PendienteAprobacion" })) };
    const router = montar("/solicitudes-compra");
    fireEvent.click(await screen.findByText("SC2026/00001"));
    expect(await screen.findByText("Pendiente de aprobación por el departamento de compras.")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Aprobar" })).toBeNull();
    expect(screen.getByRole("button", { name: "Modificar" })).toBeInTheDocument();
    pulsar("Repetir");
    await waitFor(() => expect(donde(router)).toBe("/solicitudes-compra/nuevo?copia=s1"));
    expect(await screen.findByText("Copia de la SC2026/00001, con precios actuales.")).toBeInTheDocument();
    expect(screen.queryByLabelText("Añadir un artículo")).toBeNull();
    expect(screen.getByRole("button", { name: "Añadir línea" })).toBeInTheDocument();
    expect(get.mock.calls.some(([r]) => /por-pedir|proveedores|precio/.test(String(r)))).toBe(false);
  });

  it("sin firmas la aprueba o la rechaza, con motivo, quien gestiona las compras", async () => {
    const pendiente = solicitudCompra({ situacion: "PendienteAprobacion" });
    rutas = { ...rutas, ...de(pendiente) };
    post.mockResolvedValue(solicitudCompra({ situacion: "Rechazada", decididaPor: "Ana", decididaEn: "2026-12-02T10:00:00Z", motivoDecision: "Hay existencias" }));
    montar("/solicitudes-compra/s1");
    expect(await screen.findByRole("button", { name: "Aprobar" })).toBeInTheDocument();
    pulsar("Rechazar");
    const dialogo = screen.getByRole("dialog");
    fireEvent.change(within(dialogo).getByLabelText("Motivo"), { target: { value: "Hay existencias" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Rechazar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/solicitudes/s1/rechazar", { motivo: "Hay existencias" }));
    expect(await screen.findByText(/Rechazada por Ana/)).toHaveTextContent("Hay existencias.");
    expect(screen.getByRole("button", { name: "Enviar solicitud" })).toBeInTheDocument();
    expect(valor("Descripción de la línea 1")).toBe("Taladro");
  });

  it("con una regla de aprobación se firma, no se aprueba sin más", async () => {
    rutas = { ...rutas, ...de(solicitudCompra({ situacion: "PendienteAprobacion" })), "/aprobaciones/documento": [solicitudAprobacion({ tipoDocumento: "SolicitudCompra", documentoId: "s1", referencia: "SC2026/00001" })] };
    montar("/solicitudes-compra/s1");
    expect(await screen.findByRole("tab", { name: /Aprobaci/ })).toBeInTheDocument();
    expect(screen.queryByText("Pendiente de aprobación por el departamento de compras.")).toBeNull();
  });

  it("una pedida en parte enlaza sus pedidos, y su pendiente se cierra con motivo y se reabre", async () => {
    post.mockResolvedValue(PARCIAL);
    montar("/solicitudes-compra/s2");
    expect(await screen.findByRole("button", { name: "PC2026/00007" })).toBeInTheDocument();
    expect(screen.getByText(/Hay en el almacén/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Anular" })).toBeNull();
    pulsar("Cerrar el pendiente de Guantes");
    fireEvent.change(screen.getByLabelText("Motivo"), { target: { value: "Ya no hace falta" } });
    fireEvent.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Cerrar pendiente" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/solicitudes/s2/cerrar", { motivo: "Ya no hace falta", lineaIds: ["l1"] }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    pulsar("Reabrir Cascos");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/solicitudes/s2/reabrir", { lineaIds: ["l2"] }));
  });

  it("lo pendiente de pedir se junta en un pedido por proveedor y cada uno dice cómo ha ido", async () => {
    rutas["/compras/solicitudes/por-pedir"] = [
      lineaPorPedir("l1", "Guantes", { cantidad: 10, pendiente: 6, unidad: "par", precioEstimado: 1.5, proveedorTexto: "Safe SL" }), lineaPorPedir("l2", "Papel A4", { cantidad: 3, precioEstimado: 18, proveedorId: "pr4", proveedorTexto: "Cartonajes Norte SL" }), lineaPorPedir("l3", "Tóner"),
    ];
    post.mockResolvedValue([
      { proveedor: "Safe SL", pedidoId: "pc8", numero: "PC2026/00008", situacion: "Borrador", total: 6, divisa: "EUR", error: null }, { proveedor: "Cartonajes Norte SL", pedidoId: null, numero: null, situacion: null, total: null, divisa: null, error: "Proveedor bloqueado." },
    ]);
    montar("/solicitudes-compra?vista=pedir");
    fireEvent.click(await screen.findByLabelText("Seleccionar Tóner"));
    pulsar("Crear pedido");
    expect(await screen.findByText("Indica el proveedor de «Tóner».")).toBeInTheDocument();
    fireEvent.click(screen.getByLabelText("Seleccionar Tóner"));
    escribir("Cantidad por pedir de Guantes", "4");
    fireEvent.click(screen.getByLabelText("Seleccionar Papel A4"));
    expect(screen.getByRole("toolbar")).toHaveTextContent("2 líneas · 2 pedidos · 60,00");
    pulsar("Crear pedidos");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/solicitudes/pedidos", {
      confirmar: false, lineas: [{ lineaId: "l1", cantidad: 4, proveedorId: null, proveedorTexto: "Safe SL" }, { lineaId: "l2", cantidad: 3, proveedorId: "pr4", proveedorTexto: null }],
    }));
    const hechos = await screen.findByRole("dialog");
    expect(within(hechos).getByRole("button", { name: "PC2026/00008" })).toBeInTheDocument();
    expect(within(hechos).getByText("Proveedor bloqueado.")).toBeInTheDocument();
  });
});
