import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { sesion } from "../lib/sesion";
import { eur as eurConEspacioDuro } from "../lib/format";
import type { BloqueoTercero } from "../lib/tipos";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Clientes } from "./Clientes";
import { Proveedores } from "./Proveedores";

// UI-1c2: en Clientes y Proveedores, la columna de ventas o compras del año y la vista rápida de la fila
// (contacto, actividad frente al año anterior, pendiente, riesgo, condiciones y últimas facturas).

function entrar() {
  const carga = btoa(JSON.stringify({ sub: "u1", permiso: ["cliente.leer", "cliente.gestionar", "factura.leer", "compra.leer", "gasto.leer"] }))
    .replace(/=+$/, "")
    .replace(/\+/g, "-")
    .replace(/\//g, "_");
  sesion.guardar({
    token: `cabecera.${carga}.firma`,
    usuario: { id: "u1", email: "ana@empresa.es", nombre: "Ana" } as never,
    empresa: { id: "e1", razonSocial: "Empresa SL" } as never,
  });
}

const GRANDE = {
  id: "c1", codigo: "12", nombre: "Mercados Levante SA", nombreComercial: null, nifFiscal: "A58818501", calle: "Av. del Puerto 14", codigoPostal: "46021",
  poblacion: "Valencia", provincia: "Valencia", pais: "ES", porcentajeIrpfDefecto: 0, activo: true, sujetoId: "s1", regimenIva: "General",
  formaPagoDefectoId: "fp1", comercialId: "co1", tarifaId: null, descuentoProntoPago: 2, portes: "Pagados", incoterm: null, recargoEquivalencia: false,
};
const BAR = { ...GRANDE, id: "c2", codigo: "13", nombre: "Bar La Plaza", nifFiscal: "77889900D", sujetoId: "s2", formaPagoDefectoId: null, comercialId: null, descuentoProntoPago: 0, portes: "NoAplica" };
const NUEVO = { ...BAR, id: "c3", codigo: "14", nombre: "Cliente Nuevo SL", nifFiscal: "B11111111", sujetoId: null };

const ACTIVIDAD_CLIENTES = {
  lado: "Clientes", ejercicio: 2026, hasta: "2026-12-20", base: 1500, baseAnteriorMismoPeriodo: 700, baseAnterior: 900,
  terceros: [
    { terceroId: "c1", documentos: 3, base: 1260, total: 1524.6, baseAnteriorMismoPeriodo: 700, baseAnterior: 900, ultimoDocumento: "2026-12-15" },
    { terceroId: "c2", documentos: 1, base: 240, total: 290.4, baseAnteriorMismoPeriodo: 0, baseAnterior: 0, ultimoDocumento: "2026-05-02" },
  ],
};

const ACTIVIDAD_GRANDE = {
  lado: "Clientes", terceroId: "c1", ejercicio: 2026, hasta: "2026-12-20", documentos: 3, base: 1260, total: 1524.6, baseAnteriorMismoPeriodo: 700,
  baseAnterior: 900, variacion: 80, pendiente: 3225, documentosPendientes: 5, ultimoDocumento: "2026-12-15",
  recientes: [
    { id: "f3", numero: "FA2026/000031", concepto: null, fecha: "2026-12-15", total: 605, pendiente: 605, estado: "Emitida" },
    { id: "f2", numero: "FA2026/000020", concepto: null, fecha: "2026-09-01", total: 302.5, pendiente: 0, estado: "Emitida" },
    { id: "f1", numero: "FA2026/000007", concepto: null, fecha: "2026-03-10", total: 121, pendiente: 0, estado: "Anulada" },
  ],
};

const CONTACTO_S1 = {
  sujetoId: "s1", telefono: "963 000 111", movil: "600 111 222", fax: null, web: "mercadoslevante.es",
  emails: [
    { id: "e1", email: "compras@mercadoslevante.es", uso: "General", descripcion: null },
    { id: "e2", email: "facturas@mercadoslevante.es", uso: "Facturas", descripcion: null },
  ],
  contactos: [{ id: "p1", nombre: "Lucía Ferrer", cargo: "Jefa de compras", departamento: null, telefono: null, movil: "611 222 333", email: null, principal: true, notas: null }],
  direcciones: [], fichas: [],
};

const RIESGOS = {
  aLaFecha: "2026-12-20", totalRiesgo: 3225, totalVencido: 400, superados: 0,
  clientes: [
    { clienteId: "c1", codigo: "12", nombre: "Mercados Levante SA", limite: 5000, avalVigente: 0, vencido: 400, riesgo: 3225, disponible: 1775, porcentajeConsumido: 64.5, descubierto: 0, estado: "Holgado" },
  ],
};

const BLOQUEO_VENTAS: BloqueoTercero = {
  id: "b1", sujetoId: "s2", proceso: "FacturasVenta", motivo: "Pendiente de firmar el contrato", fechaInicio: null, fechaFin: "2027-01-31", activo: true,
  nivel: "Aviso", vigente: true, ambito: "Venta", creadoPor: "Ana", creadoEn: "2026-12-01T10:00:00Z", levantadoEn: null, levantadoPor: null,
};

const PROVEEDOR = {
  id: "p1", codigo: "3", nombre: "Envases del Turia SL", nombreComercial: null, nifFiscal: "B98765432", email: "pedidos@envasesturia.es", poblacion: "Paterna",
  provincia: "Valencia", pais: "ES", porcentajeIrpfDefecto: 0, claveRetencion: null, activo: true, esAcreedor: false, tipoAcreedor: null, sujetoId: null,
  regimenIva: "General", codigoIvaDefecto: "IVA10", formaPagoDefectoId: "fp9", descuentoProntoPago: 0, portes: "Debidos", incoterm: "EXW",
  transportistaHabitualId: null, plazoEntregaDias: 3, pedidoMinimo: 150, criterioCaja: false,
};
const ASESORIA = {
  ...PROVEEDOR, id: "p2", codigo: "4", nombre: "Asesoría Turia", nifFiscal: "12345678Z", email: null, esAcreedor: true, tipoAcreedor: "Profesional",
  porcentajeIrpfDefecto: 15, claveRetencion: "G01", codigoIvaDefecto: null, formaPagoDefectoId: null, portes: "NoAplica", incoterm: null, plazoEntregaDias: null, pedidoMinimo: null,
};

const ACTIVIDAD_PROVEEDORES = {
  lado: "Proveedores", ejercicio: 2026, hasta: "2026-12-20", base: 600, baseAnteriorMismoPeriodo: 200, baseAnterior: 200,
  terceros: [{ terceroId: "p1", documentos: 2, base: 600, total: 726, baseAnteriorMismoPeriodo: 200, baseAnterior: 200, ultimoDocumento: "2026-11-30" }],
};
const ACTIVIDAD_ENVASES = {
  lado: "Proveedores", terceroId: "p1", ejercicio: 2026, hasta: "2026-12-20", documentos: 2, base: 600, total: 726, baseAnteriorMismoPeriodo: 200,
  baseAnterior: 200, variacion: 200, pendiente: 302.5, documentosPendientes: 1, ultimoDocumento: "2026-11-30",
  recientes: [
    { id: "g2", numero: "F-77", concepto: "Cajas de cartón", fecha: "2026-11-30", total: 302.5, pendiente: 302.5, estado: "Registrado" },
    { id: "g1", numero: "", concepto: "Palés", fecha: "2026-04-02", total: 423.5, pendiente: 0, estado: "Registrado" },
  ],
};

let conActividad = true;

function respuesta(ruta: string) {
  if (ruta === "/clientes") return Promise.resolve([GRANDE, BAR, NUEVO]);
  if (ruta === "/clientes/c1") return Promise.resolve(GRANDE);
  if (ruta === "/clientes/riesgos") return Promise.resolve(RIESGOS);
  if (ruta === "/clientes/actividad") return conActividad ? Promise.resolve(ACTIVIDAD_CLIENTES) : Promise.reject(new Error("No tiene permiso."));
  if (ruta === "/clientes/c1/actividad") return conActividad ? Promise.resolve(ACTIVIDAD_GRANDE) : Promise.reject(new Error("No tiene permiso."));
  if (ruta === "/clientes/c2/actividad")
    return Promise.resolve({ ...ACTIVIDAD_GRANDE, terceroId: "c2", documentos: 1, base: 240, baseAnteriorMismoPeriodo: 0, baseAnterior: 0, variacion: null, pendiente: 0, documentosPendientes: 0, recientes: [] });
  if (ruta === "/proveedores") return Promise.resolve([PROVEEDOR, ASESORIA]);
  if (ruta === "/proveedores/actividad") return Promise.resolve(ACTIVIDAD_PROVEEDORES);
  if (ruta === "/proveedores/p1/actividad") return Promise.resolve(ACTIVIDAD_ENVASES);
  if (ruta === "/proveedores/tipos-acreedor") return Promise.resolve([{ tipo: "Profesional", nombre: "Profesional" }]);
  if (ruta === "/sujetos/bloqueos/vigentes") return Promise.resolve([BLOQUEO_VENTAS]);
  if (ruta === "/sujetos/s1/contactabilidad") return Promise.resolve(CONTACTO_S1);
  if (ruta.startsWith("/sujetos/") && ruta.endsWith("/contactabilidad")) return Promise.resolve({ sujetoId: "s2", telefono: null, movil: null, fax: null, web: null, emails: [], contactos: [], direcciones: [], fichas: [] });
  if (ruta === "/formas-pago?uso=cobros") return Promise.resolve([{ id: "fp1", nombre: "Recibo a 30 días" }]);
  if (ruta === "/formas-pago?uso=pagos") return Promise.resolve([{ id: "fp9", nombre: "Transferencia a 60 días" }]);
  if (ruta === "/comerciales") return Promise.resolve([{ id: "co1", nombre: "Pedro Ruiz" }]);
  return Promise.resolve([]);
}

// Testing Library compara con el texto ya normalizado (el espacio duro antes de «€» pasa a ser un espacio normal).
const eur = (n: number) => eurConEspacioDuro(n).replace(/\u00a0/g, " ");
/** Fila de la lista (el nombre también sale en la cabecera de la vista rápida). */
const filaDe = (nombre: string) => screen.getAllByText(nombre).map((e) => e.closest<HTMLTableRowElement>("tr.fila")).find(Boolean)!;
const montar = (ui: React.JSX.Element) => render(<ProveedorToast>{ui}</ProveedorToast>);
const vista = (nombre: string) => screen.findByRole("complementary", { name: `Vista rápida · ${nombre}` });
const seccion = (panel: HTMLElement, titulo: string) => within(panel).getByRole("region", { name: titulo });

beforeEach(() => {
  get.mockReset();
  get.mockImplementation(respuesta);
  conActividad = true;
  entrar();
});
afterEach(() => {
  sesion.limpiar();
  vi.unstubAllGlobals();
});

describe("Clientes: ventas del año y vista rápida (UI-1c2)", () => {
  it("la columna de ventas del año suma lo que se ve, ordena y compara con el año anterior al pasar el ratón", async () => {
    montar(<Clientes />);
    const cabecera = await screen.findByRole("columnheader", { name: /Ventas 2026/ });
    const fila = filaDe;
    expect(within(fila("Mercados Levante SA")).getByText(eur(1260))).toHaveAttribute("title", `Mismo periodo de 2025: ${eurConEspacioDuro(700)} · Todo 2025: ${eurConEspacioDuro(900)}`);
    expect(within(fila("Bar La Plaza")).getByText(eur(240))).toBeInTheDocument();
    expect(within(fila("Cliente Nuevo SL")).getByText("—", { selector: "td.num > span" })).toBeInTheDocument();
    expect(within(screen.getByText("Totales").closest("tr")!).getByText(eur(1500))).toBeInTheDocument();

    fireEvent.click(within(cabecera).getByRole("button"));
    fireEvent.click(within(cabecera).getByRole("button"));
    expect(cabecera).toHaveAttribute("aria-sort", "descending");
    const nombres = screen.getAllByRole("row").slice(1, 4).map((r) => within(r).getAllByRole("cell")[1].textContent);
    expect(nombres).toEqual(["Mercados Levante SA", "Bar La Plaza", "Cliente Nuevo SL"]);

    fireEvent.click(screen.getByRole("button", { name: "Filtrar" }));
    fireEvent.change(screen.getByLabelText("Filtrar Ventas 2026"), { target: { value: "<1000" } });
    expect(screen.getByText("2 de 3 clientes")).toBeInTheDocument();
    expect(within(screen.getByText("Totales").closest("tr")!).getByText(eur(240))).toBeInTheDocument();
  });

  it("el clic enseña la vista rápida sin abrir la ficha: contacto, ventas, pendiente, riesgo, condiciones y últimas facturas", async () => {
    montar(<Clientes />);
    fireEvent.click(await screen.findByText("Mercados Levante SA"));
    const panel = await vista("Mercados Levante SA");
    expect(screen.queryByRole("region", { name: "Mercados Levante SA" })).not.toBeInTheDocument();
    expect(filaDe("Mercados Levante SA")).toHaveClass("seleccionada");
    // Mientras se ve el panel, la tabla deja fuera lo que ya cuenta el panel (nombre comercial, población, recargo).
    expect(screen.queryByRole("columnheader", { name: /Población/ })).not.toBeInTheDocument();
    expect(screen.getByRole("columnheader", { name: /Ventas 2026/ })).toBeInTheDocument();

    expect(within(panel).getByText("Activo")).toBeInTheDocument();
    expect(panel).toHaveTextContent("Av. del Puerto 1446021 Valencia");
    expect(panel).not.toHaveTextContent("(Valencia)");

    const contacto = seccion(panel, "Contacto");
    expect(await within(contacto).findByRole("link", { name: "963 000 111" })).toHaveAttribute("href", "tel:963000111");
    expect(within(contacto).getByRole("link", { name: "compras@mercadoslevante.es" })).toHaveAttribute("href", "mailto:compras@mercadoslevante.es");
    expect(within(contacto).getByText("facturas@mercadoslevante.es").parentElement).toHaveTextContent("· facturas");
    expect(within(contacto).getByText("Lucía Ferrer")).toBeInTheDocument();
    expect(within(contacto).getByRole("link", { name: "611 222 333" })).toBeInTheDocument();

    const ventas = await within(panel).findByRole("region", { name: "Ventas 2026" });
    expect(within(ventas).getByText(eur(1260))).toBeInTheDocument();
    expect(within(ventas).getByText("+80,0 %")).toHaveClass("sube");
    expect(within(ventas).getByText("Con impuestos").nextSibling).toHaveTextContent(eur(1524.6));
    expect(within(ventas).getByText("Hasta el 20/12/2025").nextSibling).toHaveTextContent(eur(700));
    expect(within(ventas).getByText("Todo 2025").nextSibling).toHaveTextContent(eur(900));
    expect(within(ventas).getByText("Pendiente de cobro").nextSibling).toHaveTextContent(`${eur(3225)} · 5 facturas`);

    const riesgo = seccion(panel, "Riesgo");
    expect(within(riesgo).getByText("Límite").nextSibling).toHaveTextContent(eur(5000));
    expect(within(riesgo).getByText("Vencido").nextSibling).toHaveTextContent(eur(400));
    expect(within(riesgo).getByText("Holgado")).toBeInTheDocument();

    const condiciones = seccion(panel, "Condiciones");
    expect(await within(condiciones).findByText("Recibo a 30 días")).toBeInTheDocument();
    expect(within(condiciones).getByText("Pedro Ruiz")).toBeInTheDocument();
    expect(within(condiciones).getByText("Pronto pago").nextSibling).toHaveTextContent("2 %");
    expect(within(condiciones).getByText("Pagados (los paga la empresa)")).toBeInTheDocument();
    expect(within(condiciones).queryByText("Incoterm")).not.toBeInTheDocument();

    const facturas = within(seccion(panel, "Últimas facturas")).getAllByRole("row").slice(1);
    expect(facturas.map((f) => within(f).getAllByRole("cell")[0].textContent)).toEqual(["FA2026/00003115/12/2026", "FA2026/00002001/09/2026", "FA2026/00000710/03/2026"]);
    expect(within(facturas[0]).getAllByRole("cell")[2]).toHaveTextContent(eur(605));
    expect(within(facturas[1]).getByText("Cobrada")).toBeInTheDocument();
    expect(within(facturas[2]).getByText("Anulada")).toBeInTheDocument();
  });

  it("las flechas llevan la vista a la fila siguiente; Abrir ficha, el doble clic e Intro abren la ficha; Escape la cierra", async () => {
    montar(<Clientes />);
    const fila = (await screen.findByText("Mercados Levante SA")).closest("tr")!;
    fireEvent.click(fila);
    await vista("Mercados Levante SA");
    fireEvent.keyDown(fila, { key: "ArrowDown" });
    const panel = await vista("Bar La Plaza");
    // El aviso vigente de facturas sale arriba con su motivo y hasta cuándo.
    const aviso = within(panel).getByText("Aviso · facturas de venta").closest("li")!;
    expect(aviso).toHaveTextContent("Pendiente de firmar el contrato");
    expect(aviso).toHaveTextContent("Hasta el 31/01/2027");
    expect(within(panel).getByText("Sin teléfonos ni correos.")).toBeInTheDocument();
    const ventas = await within(panel).findByRole("region", { name: "Ventas 2026" });
    expect(within(ventas).queryByText(/%$/)).not.toBeInTheDocument();
    expect(within(ventas).getByText("Todo 2025").nextSibling).toHaveTextContent("Sin ventas");
    expect(within(ventas).queryByText(/^Hasta el/)).not.toBeInTheDocument();
    expect(within(seccion(panel, "Condiciones")).getByText("La de la empresa")).toBeInTheDocument();
    expect(within(seccion(panel, "Condiciones")).getByText("Sin comercial")).toBeInTheDocument();

    fireEvent.keyDown(panel, { key: "Escape" });
    await waitFor(() => expect(screen.queryByRole("complementary")).not.toBeInTheDocument());
    expect(screen.getByRole("columnheader", { name: /Población/ })).toBeInTheDocument();

    fireEvent.click(filaDe("Mercados Levante SA"));
    fireEvent.click(within(await vista("Mercados Levante SA")).getByRole("button", { name: "Abrir ficha" }));
    expect(await screen.findByRole("region", { name: "Mercados Levante SA" })).toBeInTheDocument();
  });

  it("un cliente sin sujeto ni ventas enseña lo que tiene; sin permiso de facturas no hay columna ni ventas", async () => {
    conActividad = false;
    montar(<Clientes />);
    fireEvent.click(await screen.findByText("Cliente Nuevo SL"));
    const panel = await vista("Cliente Nuevo SL");
    expect(screen.queryByRole("columnheader", { name: /Ventas/ })).not.toBeInTheDocument();
    expect(within(panel).getByText("Sin teléfonos ni correos.")).toBeInTheDocument();
    await waitFor(() => expect(within(panel).queryByText("Leyendo la actividad…")).not.toBeInTheDocument());
    expect(within(panel).queryByRole("region", { name: /Ventas/ })).not.toBeInTheDocument();
    expect(within(panel).queryByRole("region", { name: "Riesgo" })).not.toBeInTheDocument();
    // Los maestros se leen una sola vez aunque se mire otra fila.
    fireEvent.click(filaDe("Bar La Plaza"));
    await vista("Bar La Plaza");
    expect(get.mock.calls.filter(([r]) => r === "/comerciales")).toHaveLength(1);
  });

  it("en una pantalla estrecha el clic abre la ficha directamente", async () => {
    vi.stubGlobal("matchMedia", (q: string) => ({ matches: q.includes("max-width"), media: q, addEventListener: () => {}, removeEventListener: () => {} }));
    montar(<Clientes />);
    fireEvent.click(await screen.findByText("Mercados Levante SA"));
    expect(await screen.findByRole("region", { name: "Mercados Levante SA" })).toBeInTheDocument();
    expect(screen.queryByRole("complementary")).not.toBeInTheDocument();
  });
});

describe("Proveedores: compras del año y vista rápida (UI-1c2)", () => {
  it("la columna de compras del año y la vista con condiciones de compra, fiscal y pendiente de pago", async () => {
    montar(<Proveedores />);
    await screen.findByRole("columnheader", { name: /Compras 2026/ });
    expect(within(filaDe("Envases del Turia SL")).getByText(eur(600))).toBeInTheDocument();

    fireEvent.click(filaDe("Envases del Turia SL"));
    const panel = await vista("Envases del Turia SL");
    expect(within(panel).getByText("Proveedor")).toBeInTheDocument();
    // Sin sujeto, el correo es el de la ficha.
    expect(within(seccion(panel, "Contacto")).getByRole("link", { name: "pedidos@envasesturia.es" })).toBeInTheDocument();

    const compras = await within(panel).findByRole("region", { name: "Compras 2026" });
    expect(within(compras).getByText("+200,0 %")).toBeInTheDocument();
    expect(within(compras).getByText("Facturas recibidas").nextSibling).toHaveTextContent("2");
    expect(within(compras).getByText("Pendiente de pago").nextSibling).toHaveTextContent(`${eur(302.5)} · 1 factura`);

    const condiciones = seccion(panel, "Condiciones de compra");
    expect(await within(condiciones).findByText("Transferencia a 60 días")).toBeInTheDocument();
    expect(within(condiciones).getByText("Debidos (los pagamos nosotros)")).toBeInTheDocument();
    expect(within(condiciones).getByText("EXW · En fábrica")).toBeInTheDocument();
    expect(within(condiciones).getByText("3 días")).toBeInTheDocument();
    expect(within(condiciones).getByText("Pedido mínimo").nextSibling).toHaveTextContent(eur(150));

    const fiscal = seccion(panel, "Fiscal");
    expect(within(fiscal).getByText("IVA por defecto").nextSibling).toHaveTextContent("IVA10");
    expect(within(fiscal).getByText("Retención").nextSibling).toHaveTextContent("Sin retención");

    const facturas = within(seccion(panel, "Últimas facturas")).getAllByRole("row").slice(1);
    expect(within(facturas[0]).getByText("F-77")).toBeInTheDocument();
    // Un gasto sin número de factura del proveedor se reconoce por su concepto.
    expect(within(facturas[1]).getByText("Palés")).toBeInTheDocument();
    expect(within(facturas[1]).getByText("Pagada")).toBeInTheDocument();
  });

  it("un acreedor profesional enseña su retención y su tipo", async () => {
    montar(<Proveedores />);
    fireEvent.click(await screen.findByText("Asesoría Turia"));
    const panel = await vista("Asesoría Turia");
    expect(within(panel).getByText("Acreedor · Profesional")).toBeInTheDocument();
    expect(within(seccion(panel, "Fiscal")).getByText("Retención").nextSibling).toHaveTextContent("15 % · G01");
    expect(within(seccion(panel, "Fiscal")).getByText("IVA por defecto").nextSibling).toHaveTextContent("El general de la empresa");
    expect(within(seccion(panel, "Condiciones de compra")).queryByText("Portes")).not.toBeInTheDocument();
  });
});
