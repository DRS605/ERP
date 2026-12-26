// «Documentos de compra pendientes»: pedidos por recibir, albaranes por facturar con su cotejo y devoluciones por compensar, y lo que se hace con varios a la vez.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, descargar, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), descargar: vi.fn(), permisos: { quitados: [] as string[] } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put }, ApiError: class extends Error {} }));
vi.mock("../lib/listadoTerceros", () => ({ descargarListado: descargar }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => !permisos.quitados.includes(p), token: "t", usuario: null, empresa: null } }));

import { PendientesCompra } from "./PendientesCompra";

const totales = (mas: object) => ({ documentos: 1, lineas: 1, importe: 0, kilos: null, cantidad: null, disponible: null, porRecibir: null, ...mas });
const linea = (mas: object) => ({
  pedidoId: "p1", pedido: "PC2026/00007", fecha: "2026-12-01", fechaPrevista: "2026-12-16", diasDeRetraso: 10, enviado: true, proveedorId: "v1", proveedor: "Cartonajes Júcar SL", referencia: "OF-9", comprador: "Marta Ruiz", almacen: null,
  lineaId: "l1", productoId: "a1", codigo: "CAJA-40", descripcion: "Caja de cartón", referenciaProveedor: "CJ40", unidad: "caja", familiaId: null, familia: null, pedida: 10, recibida: 6, facturada: 0, pendiente: 4, pendienteBase: 80, unidadBase: "ud",
  importe: 96, kilos: 40, reclamado: null, ...mas,
});
const PEDIDOS = {
  agrupacion: "Proveedor", total: { situacion: "", documentos: 3, importe: 156 },
  situaciones: [{ situacion: "ConRetraso", documentos: 1, importe: 96 }, { situacion: "Prevista", documentos: 1, importe: 40 }, { situacion: "SinEnviar", documentos: 1, importe: 20 }],
  totales: totales({ documentos: 3, lineas: 3, importe: 156, kilos: 40 }), hayMas: false,
  grupos: [
    { clave: "v1", nombre: "Cartonajes Júcar SL", id: "v1", unidad: null, totales: totales({ documentos: 2, lineas: 2, importe: 136, kilos: 40 }), lineas: [
      linea({}), linea({ pedidoId: "p2", pedido: "PC2026/00009", lineaId: "l2", fechaPrevista: null, diasDeRetraso: 0, recibida: 0, facturada: 2, pendiente: 10, importe: 40, kilos: null, reclamado: "2026-12-20" }),
    ] },
    { clave: "v2", nombre: "Films del Norte SA", id: "v2", unidad: null, totales: totales({ importe: 20 }), lineas: [linea({ pedidoId: "p3", pedido: "PC2026/00011", lineaId: "l3", proveedorId: "v2", proveedor: "Films del Norte SA", enviado: false, diasDeRetraso: 0, importe: 20, kilos: null })] },
  ],
};
const ALBARANES = {
  agrupacion: "Proveedor", total: { situacion: "", documentos: 1, importe: 100 }, situaciones: [{ situacion: "SinPrecio", documentos: 0, importe: 0 }, { situacion: "PorFacturar", documentos: 0, importe: 0 }, { situacion: "FueraDePlazo", documentos: 1, importe: 100 }],
  totales: totales({ importe: 100 }), hayMas: false,
  grupos: [{ clave: "v1", nombre: "Cartonajes Júcar SL", id: "v1", unidad: null, totales: totales({ importe: 100 }), lineas: [{
    id: "r1", numero: "AC2026/00004", fecha: "2026-10-20", dias: 67, proveedorId: "v1", proveedor: "Cartonajes Júcar SL", referencia: "2214", almacen: null, pedidos: [{ id: "p1", numeroCompleto: "PC2026/00007" }],
    estado: "FacturadoParcial", situacion: "FueraDePlazo", sinPrecio: 0, plazo: "2026-11-15", contabilizado: false, enCuenta: 0, base: 250, importe: 100,
  }] }],
};
const DEVOLUCIONES = {
  agrupacion: "Proveedor", total: { situacion: "", documentos: 1, importe: 24 }, situaciones: [{ situacion: "PorEnviar", documentos: 0, importe: 0 }, { situacion: "PorAbonar", documentos: 1, importe: 24 }, { situacion: "PorReponer", documentos: 0, importe: 0 }],
  totales: totales({ importe: 24 }), hayMas: false,
  grupos: [{ clave: "v1", nombre: "Cartonajes Júcar SL", id: "v1", unidad: null, totales: totales({ importe: 24 }), lineas: [{
    id: "d1", numero: "DP2026/00002", fecha: "2026-12-20", fechaSalida: "2026-12-21", dias: 5, proveedorId: "v1", proveedor: "Cartonajes Júcar SL", situacion: "PorAbonar", causa: "Defectuosa", autorizacion: "RMA-7", referencia: null,
    articulos: "Caja de cartón", albaranes: [{ id: "r1", numeroCompleto: "AC2026/00004" }], total: 24, importe: 24,
  }] }],
};
const COTEJO = { cuenta: "4009", saldo: 110, albaranes: 100, porRegularizar: 0, sinContabilizar: 1, importeSinContabilizar: 100, diferencia: 10 };

let router: ReturnType<typeof createMemoryRouter>;
let cotejo: object | null;
const abrir = (consulta = "") =>
  render(<ProveedorToast><RouterProvider router={(router = createMemoryRouter([{ path: "/pendientes-compra", element: <PendientesCompra /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [`/pendientes-compra${consulta}`] }))} /></ProveedorToast>);
const informes = () => get.mock.calls.map(([r]) => r as string).filter((r) => r.startsWith("/informes/"));
const texto = (e: HTMLElement) => e.textContent!.replace(/\u00a0/g, " ");
const elegir = (nombre: RegExp) => fireEvent.click(screen.getByRole("checkbox", { name: nombre }));

describe("Documentos de compra pendientes", () => {
  beforeEach(() => {
    permisos.quitados = [];
    cotejo = COTEJO;
    descargar.mockReset().mockResolvedValue(undefined);
    post.mockReset().mockResolvedValue({});
    get.mockReset().mockImplementation((ruta: string) => {
      const clase = /^\/informes\/compras-pendientes\/(\w+)/.exec(ruta)?.[1];
      return Promise.resolve(clase ? { pedidos: PEDIDOS, albaranes: ALBARANES, devoluciones: DEVOLUCIONES, cotejo }[clase] : ruta.startsWith("/proveedores/v1") ? { id: "v1", nombre: "Cartonajes Júcar SL" } : []);
    });
  });

  it("junta por proveedor las líneas por recibir, con su retraso, lo ya recibido y la última reclamación", async () => {
    abrir();
    const jucar = await screen.findByRole("rowgroup", { name: "Cartonajes Júcar SL" });
    expect(texto(jucar)).toContain("10 días de retraso");
    expect(texto(jucar)).toContain("Recibida: 6 de 10");
    expect(texto(jucar)).toContain("Sin fecha");
    expect(texto(jucar)).toContain("Reclamado: 20/12/2026");
    expect(texto(jucar)).toContain("Facturada: 2");
    expect(within(screen.getByRole("rowgroup", { name: "Films del Norte SA" })).getByText("Sin enviar")).toBeInTheDocument();
    expect(texto(screen.getByRole("table"))).toMatch(/Total · 3 pedidos.*156,00 €$/);
  });

  it("filtra por situación, agrupa y lo guarda en la dirección", async () => {
    abrir();
    await screen.findByRole("rowgroup", { name: "Cartonajes Júcar SL" });
    fireEvent.click(within(screen.getByRole("group", { name: "Situación" })).getByRole("button", { name: /Con retraso/ }));
    await waitFor(() => expect(informes().slice(-1)[0]).toBe("/informes/compras-pendientes/pedidos?situacion=ConRetraso"));
    fireEvent.change(screen.getByLabelText("Agrupar por"), { target: { value: "Articulo" } });
    await waitFor(() => expect(informes().slice(-1)[0]).toBe("/informes/compras-pendientes/pedidos?agrupar=Articulo&situacion=ConRetraso"));
    await waitFor(() => expect(router.state.location.search).toContain("situacion=ConRetraso"));
  });

  it("registra en un albarán lo de varios pedidos de un proveedor y no lo ofrece si son de varios", async () => {
    abrir();
    await screen.findByRole("rowgroup", { name: "Cartonajes Júcar SL" });
    elegir(/PC2026\/00007/); elegir(/PC2026\/00011/);
    const barra = screen.getByRole("toolbar", { name: "Acciones con los pedidos seleccionados" });
    expect(within(barra).queryByRole("button", { name: "Registrar recepción" })).toBeNull();
    elegir(/PC2026\/00011/); elegir(/PC2026\/00009/);
    fireEvent.click(within(barra).getByRole("button", { name: "Registrar recepción" }));
    await waitFor(() => expect(router.state.location.pathname + router.state.location.search).toBe("/albaranes-compra/nuevo?pedidos=p1,p2"));
  });

  it("reclama la entrega de cada pedido y dice cuál no se ha podido", async () => {
    post.mockImplementation((ruta: string) => (ruta.includes("p2") ? Promise.reject(new Error("El proveedor no tiene correo electrónico.")) : Promise.resolve({})));
    abrir();
    await screen.findByRole("rowgroup", { name: "Cartonajes Júcar SL" });
    elegir(/PC2026\/00007/); elegir(/PC2026\/00009/);
    fireEvent.click(screen.getByRole("button", { name: "Reclamar entrega" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/pedidos/p2/reclamar", {}));
    expect(post).toHaveBeenCalledWith("/compras/pedidos/p1/reclamar", {});
    expect(await screen.findByText(/El proveedor no tiene correo electrónico\./)).toBeInTheDocument();
    expect(await screen.findByText("Entrega reclamada al proveedor.")).toBeInTheDocument();
  });

  it("los albaranes llevan su plazo y el cotejo con la cuenta, y se facturan juntos", async () => {
    abrir("?ver=albaranes");
    const jucar = await screen.findByRole("rowgroup", { name: "Cartonajes Júcar SL" });
    expect(texto(jucar)).toContain("Fuera de plazo");
    expect(texto(jucar)).toContain("Sin contabilizar");
    expect(texto(jucar)).toContain("de 250,00 €");
    const cuenta = await screen.findByRole("region", { name: "Cotejo con la cuenta 4009" });
    expect(texto(cuenta)).toContain("Diferencia10,00 €");
    expect(texto(cuenta)).toContain("Albaranes sin contabilizar · 1100,00 €");
    elegir(/AC2026\/00004/);
    fireEvent.click(screen.getByRole("button", { name: "Registrar factura" }));
    await waitFor(() => expect(router.state.location.search).toBe("?albaranes=r1"));
  });

  it("sin contabilidad de albaranes no hay cotejo", async () => {
    cotejo = null;
    abrir("?ver=albaranes");
    await screen.findByRole("rowgroup", { name: "Cartonajes Júcar SL" });
    expect(screen.queryByRole("region", { name: /Cotejo/ })).toBeNull();
  });

  it("las devoluciones pendientes de abono se abonan desde aquí", async () => {
    abrir("?ver=devoluciones&proveedor=v1");
    const jucar = await screen.findByRole("rowgroup", { name: "Cartonajes Júcar SL" });
    expect(texto(jucar)).toContain("Mercancía defectuosa");
    expect(texto(jucar)).toContain("Autorización: RMA-7");
    elegir(/DP2026\/00002/);
    fireEvent.click(screen.getByRole("button", { name: "Registrar abono" }));
    await waitFor(() => expect(router.state.location.search).toBe("?devoluciones=d1"));
  });

  it("sin permiso de compras ni de facturas solo se consulta", async () => {
    permisos.quitados = ["compra.gestionar", "gasto.gestionar"];
    abrir();
    await screen.findByRole("rowgroup", { name: "Cartonajes Júcar SL" });
    elegir(/PC2026\/00007/);
    expect(screen.queryByRole("button", { name: "Reclamar entrega" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Registrar recepción" })).toBeNull();
  });
});
