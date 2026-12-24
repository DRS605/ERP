// «Documentos pendientes»: presupuestos, líneas de pedido y albaranes que esperan algo, y lo que se hace con varios a la vez.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, descargar, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), descargar: vi.fn(), permisos: { quitados: [] as string[] } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put }, ApiError: class extends Error {} }));
vi.mock("../lib/listadoTerceros", () => ({ descargarListado: descargar }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => !permisos.quitados.includes(p), token: "t", usuario: null, empresa: null } }));

import { DocumentosPendientes } from "./DocumentosPendientes";

const totales = (mas: object) => ({ documentos: 1, lineas: 1, importe: 0, kilos: null, cantidad: null, disponible: null, porRecibir: null, ...mas });
const linea = (mas: object) => ({
  pedidoId: "p1", pedido: "PV2026/00017", fecha: "2026-12-20", fechaEntrega: "2026-12-23", urgente: true, referencia: "OC-7", clienteId: "c1", cliente: "Bar La Plaza", pagadorId: "c1", destino: "", comercialId: null, comercial: null,
  almacenId: null, almacen: null, transportista: null, lineaId: "l1", productoId: "a1", codigo: "ZUMO-1L", descripcion: "Zumo de naranja", unidad: "ud", familiaId: null, familia: null, pedida: 6, servida: 0, pendiente: 6, disponible: 3, falta: 3,
  importe: 13.82, kilos: 6.24, ...mas,
});
const PEDIDOS = {
  agrupacion: "Cliente", total: { situacion: "", documentos: 2, importe: 33.82 },
  situaciones: [{ situacion: "ConRetraso", documentos: 1, importe: 13.82 }, { situacion: "Servible", documentos: 1, importe: 20 }, { situacion: "ConFalta", documentos: 1, importe: 13.82 }],
  totales: totales({ documentos: 2, lineas: 3, importe: 33.82, kilos: 6.24 }), hayMas: false,
  grupos: [
    { clave: "c1", nombre: "Bar La Plaza", id: "c1", unidad: null, totales: totales({ importe: 13.82, kilos: 6.24 }), lineas: [{ linea: linea({}), zona: null, diasDeRetraso: 1, porRecibir: 12, servible: false }] },
    {
      clave: "c2", nombre: "Hotel Mirador", id: "c2", unidad: null, totales: totales({ lineas: 2, importe: 20 }), lineas: [
        { linea: linea({ pedidoId: "p2", pedido: "PV2026/00018", clienteId: "c2", cliente: "Hotel Mirador", lineaId: "l2", urgente: false, fechaEntrega: null, disponible: 10, falta: 0, importe: 15, kilos: null }), zona: null, diasDeRetraso: 0, porRecibir: 0, servible: true },
        { linea: linea({ pedidoId: "p2", pedido: "PV2026/00018", clienteId: "c2", cliente: "Hotel Mirador", lineaId: "l3", urgente: false, fechaEntrega: null, disponible: 10, falta: 0, importe: 5, kilos: null }), zona: null, diasDeRetraso: 0, porRecibir: 0, servible: true },
      ],
    },
  ],
};
const presupuesto = (mas: object) => ({ id: "o1", numero: "P2026/000006", version: 1, referencia: null, fecha: "2026-11-14", validez: "2026-11-29", clienteId: "c1", cliente: "Bar La Plaza", comercial: null, zona: null, situacion: "Caducado", diasRestantes: -25, diasDesdeEnvio: 3, importe: 600, ...mas });
const PRESUPUESTOS = {
  agrupacion: "Situacion", total: { situacion: "", documentos: 2, importe: 900 }, situaciones: [{ situacion: "Caducado", documentos: 1, importe: 600 }, { situacion: "AceptadoEnParte", documentos: 1, importe: 300 }],
  totales: totales({ documentos: 2, lineas: 2, importe: 900 }), hayMas: false,
  grupos: [
    { clave: "Caducado", nombre: "Caducado", id: null, unidad: null, totales: totales({ importe: 600 }), lineas: [presupuesto({})] },
    { clave: "AceptadoEnParte", nombre: "Aceptado en parte", id: null, unidad: null, totales: totales({ importe: 300 }), lineas: [presupuesto({ id: "o2", numero: "P2026/000009", situacion: "AceptadoEnParte", diasRestantes: null, importe: 300 })] },
  ],
};
const ALBARANES = {
  agrupacion: "Cliente", total: { situacion: "", documentos: 1, importe: 100 }, situaciones: [{ situacion: "SinPrecio", documentos: 0, importe: 0 }, { situacion: "PorFacturar", documentos: 0, importe: 0 }, { situacion: "FueraDePlazo", documentos: 1, importe: 100 }],
  totales: totales({ importe: 100 }), hayMas: false,
  grupos: [{ clave: "c3", nombre: "Grupo Hoteles", id: "c3", unidad: null, totales: totales({ importe: 100 }), lineas: [{
    id: "v1", numero: "AV2026/00002", fecha: "2026-10-02", dias: 83, referencia: null, clienteId: "c2", cliente: "Hotel Mirador", pagadorId: "c3", pagador: "Grupo Hoteles", comercial: null, zona: null, almacen: null, pedidos: [{ id: "p9", numero: "PV2026/00001" }],
    estado: "FacturadoParcial", situacion: "FueraDePlazo", sinPrecio: 0, plazo: "2026-11-15", base: 250, importe: 100,
  }] }],
};

let informes: Record<string, object>;
let router: ReturnType<typeof createMemoryRouter>;
const abrir = (consulta = "") => render(<ProveedorToast><RouterProvider router={(router = createMemoryRouter([{ path: "/documentos-pendientes", element: <DocumentosPendientes /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [`/documentos-pendientes${consulta}`] }))} /></ProveedorToast>);
const pedidos = () => get.mock.calls.map(([r]) => r as string).filter((r) => r.startsWith("/informes/"));
const texto = (e: HTMLElement) => e.textContent!.replace(/\u00a0/g, " ");
const situaciones = () => within(screen.getByRole("group", { name: "Situación" }));

describe("Documentos pendientes", () => {
  beforeEach(() => {
    informes = { pedidos: PEDIDOS, presupuestos: PRESUPUESTOS, albaranes: ALBARANES };
    permisos.quitados = [];
    descargar.mockReset().mockResolvedValue(undefined);
    post.mockReset().mockResolvedValue({});
    put.mockReset().mockResolvedValue({});
    get.mockReset().mockImplementation((ruta: string) => {
      const clase = /^\/informes\/documentos-pendientes\/(\w+)/.exec(ruta)?.[1];
      return Promise.resolve(clase ? informes[clase] : ruta === "/comerciales" ? [{ id: "k1", nombre: "Lucía Ferrer", activo: true }] : ruta.startsWith("/clientes/") ? { id: "c1", nombre: "Bar La Plaza" } : []);
    });
  });

  it("junta las líneas de cada cliente con sus totales, lo que falta y lo que está por recibir", async () => {
    abrir();
    const bar = await screen.findByRole("rowgroup", { name: "Bar La Plaza" });
    expect(texto(bar)).toContain("Bar La Plaza 1 pedido6,2413,82 €");
    expect(texto(bar)).toContain("1 día de retraso");
    expect(texto(bar)).toContain("Falta: 3 · Por recibir: 12");
    expect(within(bar).getByText("Urgente")).toBeInTheDocument();
    expect(texto(screen.getByRole("rowgroup", { name: "Hotel Mirador" }))).toContain("Sin fecha");
    expect(texto(screen.getByRole("table"))).toMatch(/Total · 2 pedidos6,2433,82 €$/);
    expect(pedidos()).toEqual(["/informes/documentos-pendientes/pedidos"]);
  });

  it("al pulsar una situación se ven solo esos, y la dirección lo conserva", async () => {
    abrir();
    await screen.findByRole("table");
    fireEvent.click(situaciones().getByRole("button", { name: /^Existencias insuficientes/ }));
    await waitFor(() => expect(pedidos().pop()).toBe("/informes/documentos-pendientes/pedidos?situacion=ConFalta"));
    expect(situaciones().getByRole("button", { name: /^Existencias insuficientes/ })).toHaveAttribute("aria-pressed", "true");
    await waitFor(() => expect(router.state.location.search).toBe("?ver=pedidos&situacion=ConFalta"));
    // Otra vez, se quita.
    fireEvent.click(situaciones().getByRole("button", { name: /^Existencias insuficientes/ }));
    await waitFor(() => expect(router.state.location.search).toBe("?ver=pedidos"));
  });

  it("abre lo que dice la dirección, con el nombre del cliente, y descarga lo que se ve", async () => {
    abrir("?ver=pedidos&cliente=c1&agrupar=Articulo&hasta=2026-12-31");
    await screen.findByRole("table");
    expect(await screen.findByText("Bar La Plaza", { selector: ".elegido span" })).toBeInTheDocument();
    expect(screen.getByLabelText("Agrupar por")).toHaveValue("Articulo");
    fireEvent.click(screen.getByRole("button", { name: "Resumen" }));
    expect(screen.queryByText("OC-7")).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Imprimir" }));
    await waitFor(() => expect(descargar.mock.calls[0][0]).toMatch(/^\/informes\/documentos-pendientes\/pedidos\/pdf\?.*cliente=c1.*agrupar=Articulo.*resumen=true$/));
    expect(descargar.mock.calls[0][1]).toMatch(/^pedidos-pendientes-\d{8}\.pdf$/);
  });

  it("en el resumen cada grupo se abre por separado", async () => {
    abrir();
    await screen.findByRole("table");
    fireEvent.click(screen.getByRole("button", { name: "Resumen" }));
    expect(screen.queryByText("PV2026/00017")).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Bar La Plaza", expanded: false }));
    expect(screen.getByText("PV2026/00017")).toBeInTheDocument();
    expect(screen.queryByText("PV2026/00018")).not.toBeInTheDocument();
  });

  it("los pedidos seleccionados pasan a la entrega en bloque, cada uno una vez", async () => {
    abrir();
    await screen.findByRole("table");
    fireEvent.click(screen.getByRole("checkbox", { name: "Seleccionar todos" }));
    const barra = screen.getByRole("toolbar");
    expect(texto(barra)).toContain("2 seleccionados · 33,82 €");
    fireEvent.click(within(barra).getByRole("button", { name: "Generar albaranes" }));
    await waitFor(() => expect(router.state.location.pathname + router.state.location.search).toBe("/entregas-bloque?pedidos=p1,p2"));
  });

  it("los albaranes dicen su plazo y a quién se facturan, y pasan a facturarse en bloque", async () => {
    abrir("?ver=albaranes");
    const grupo = await screen.findByRole("rowgroup", { name: "Grupo Hoteles" });
    expect(texto(grupo)).toContain("Hace 83 días");
    expect(texto(grupo)).toContain("Facturar a: Grupo Hoteles");
    expect(texto(grupo)).toContain("100,00 €de 250,00 €");
    for (const marca of ["Fuera de plazo", "Facturado en parte"]) expect(within(grupo).getByText(marca)).toBeInTheDocument();
    fireEvent.click(within(grupo).getByRole("checkbox", { name: "Seleccionar AV2026/00002" }));
    fireEvent.click(screen.getByRole("button", { name: "Facturar" }));
    await waitFor(() => expect(router.state.location.pathname + router.state.location.search).toBe("/facturacion-bloque?albaranes=v1"));
  });

  it("a los presupuestos abiertos se les modifica la validez, y al aceptado en parte se le cierra lo pendiente", async () => {
    abrir("?ver=presupuestos");
    await screen.findByRole("table");
    fireEvent.click(screen.getByRole("checkbox", { name: "Seleccionar todos" }));
    fireEvent.click(screen.getByRole("button", { name: "Modificar validez" }));
    const validez = screen.getByRole("dialog", { name: "Modificar validez de 1 presupuesto" });
    fireEvent.change(within(validez).getByLabelText("Válido hasta"), { target: { value: "2027-01-31" } });
    fireEvent.click(within(validez).getByRole("button", { name: "Modificar" }));
    await waitFor(() => expect(put.mock.calls).toEqual([["/presupuestos/o1/validez", { validez: "2027-01-31" }]]));
    expect(await screen.findByText("Validez modificada.")).toBeInTheDocument();
    // Hecho, se vuelve a leer y no queda nada seleccionado.
    await waitFor(() => expect(pedidos()).toHaveLength(2));
    expect(screen.queryByRole("toolbar")).not.toBeInTheDocument();

    fireEvent.click(await screen.findByRole("checkbox", { name: "Seleccionar P2026/000009" }));
    expect(screen.queryByRole("button", { name: "Rechazar" })).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Cerrar pendiente" }));
    const cerrar = screen.getByRole("dialog", { name: "Cerrar lo pendiente de 1 presupuesto" });
    fireEvent.change(within(cerrar).getByRole("textbox"), { target: { value: "Sin presupuesto municipal" } });
    fireEvent.click(within(cerrar).getByRole("button", { name: "Cerrar pendiente" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/presupuestos/o2/cerrar", { motivo: "Sin presupuesto municipal" }));
  });

  it("si alguno no se puede rechazar se dice cuál y sigue seleccionado", async () => {
    post.mockRejectedValue(new Error("El presupuesto ya está aceptado."));
    abrir("?ver=presupuestos");
    fireEvent.click(await screen.findByRole("checkbox", { name: "Seleccionar P2026/000006" }));
    fireEvent.click(screen.getByRole("button", { name: "Rechazar" }));
    const dialogo = screen.getByRole("dialog", { name: "Rechazar 1 presupuesto" });
    fireEvent.change(within(dialogo).getByRole("textbox"), { target: { value: "Sin respuesta" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Rechazar" }));
    const fallo = await within(screen.getByRole("toolbar")).findByRole("alert");
    expect(texto(fallo)).toBe("1 sin modificar:P2026/000006 de Bar La Plaza: El presupuesto ya está aceptado.");
  });

  it("sin permiso para emitir no se modifica nada, y sin exportar no hay hoja de cálculo", async () => {
    permisos.quitados = ["factura.emitir", "datos.exportar"];
    abrir("?ver=presupuestos");
    fireEvent.click(await screen.findByRole("checkbox", { name: "Seleccionar todos" }));
    for (const nombre of ["Modificar validez", "Rechazar", "Cerrar pendiente", "Hoja de cálculo"]) expect(screen.queryByRole("button", { name: nombre })).not.toBeInTheDocument();
  });

  it("al cambiar de clase se conservan el cliente y el comercial, y sin nada pendiente lo dice", async () => {
    informes.albaranes = { ...ALBARANES, grupos: [], totales: totales({ documentos: 0, lineas: 0 }) };
    abrir("?ver=pedidos&comercial=k1&situacion=ConFalta&agrupar=Articulo");
    await screen.findByRole("table");
    fireEvent.click(screen.getByRole("button", { name: "Albaranes" }));
    await waitFor(() => expect(pedidos().pop()).toBe("/informes/documentos-pendientes/albaranes?comercial=k1"));
    expect(await screen.findByText("Sin resultados.")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Imprimir" })).toBeDisabled();
  });
});
