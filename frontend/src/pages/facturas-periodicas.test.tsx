// V4a: las facturas periódicas: la lista con lo que hay que hacer, la ficha con lo que se factura cada vez, su calendario y su historial, y la revisión de precios.
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";

const { get, post, put, del, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import { NINGUNO } from "../lib/cabeceraVenta";
import type { DatosCargo } from "../lib/cargosVenta";
import {
  cargosDePeriodica, copiaDePeriodica, cuerpoPeriodica, diasPosibles, faltaEnPeriodica, formularioDePeriodica, formularioPeriodicaVacio, periodosDe, sonLosDeSiempre, type FacturaPeriodica, type ParaPeriodica, type PeriodicaEnLista, type PeriodicaPrevista,
} from "../lib/facturasPeriodicas";
import { facturaEnLista } from "../lib/facturas.fixture";
import { hoyIso, masDias } from "../lib/hoy";
import type { PrecioResuelto } from "../lib/tarifas";
import { ProveedorToast } from "../lib/toast";
import { FacturasRecurrentes } from "./FacturasRecurrentes";

const AGUA = { id: "p1", nombre: "Agua 1L", referencia: "A1", precioUnitario: 20, codigoIva: "IVA21" };
const PRECIO: PrecioResuelto = {
  productoId: "p1", precio: 11.4, precioSinDescuento: 12, descuentoPorcentaje: 5, precioConIva: 13.79, origen: "Tarifa", tarifaId: "t1", tarifaNombre: "Mayorista", ambito: "Articulo", cantidadDesde: 0, hasta: null,
  permiteCambiar: true, faltaCambio: null, sobre: null,
};
const enLista = (id: string, mas: Partial<PeriodicaEnLista> = {}): PeriodicaEnLista => ({
  id, nombre: `Cuota ${id}`, clienteId: "c1", clienteNombre: "Mayorista SL", periodicidad: "Mensual", proximaEmision: "2099-01-01", activa: true, estado: "Activa", total: 121, base: 100, alMes: 100, segunTarifa: false, fechaFin: null,
  maximoFacturas: null, ultimaCuota: 3, facturasGeneradas: 3, ultimaEmision: "2026-12-01", emisionAutomatica: true, enviarPorCorreo: false, responsableNombre: "Ana", tocaEmitir: false, tocaRevisar: false, proximaRevision: null,
  sinFacturar: 0, ultimoFallo: null, ...mas,
});
const linea = (descripcion: string, mas: object = {}) => ({ descripcion, cantidad: 1, precioUnitario: 100, porcentajeDescuento: 0, codigoIva: "IVA21", base: 100, productoId: null, segunTarifa: false, ...mas });
const CUOTA: FacturaPeriodica = {
  ...enLista("r1"), nombre: "Cuota", porcentajeIrpf: 15, baseImponible: 100, diaDelMes: null, periodo: "Corriente", responsableId: "u1", cabecera: { referencia: "Contrato {año}" }, cambioAcordado: null, cargos: null, revision: "Ninguna",
  revisionPorcentaje: null, lineas: [linea("Cuota de {mes}")], toca: null, sinFacturar: [], ultimoFalloEn: null, creadoEn: "2026-01-01T09:00:00Z",
  sucesos: [{ en: "2026-12-01T06:00:00Z", tipo: "Emitida", texto: "Se emite la factura FA2026/000007 del 01/12/2026.", quien: null, facturaId: "f7" }, { en: "2026-01-01T09:00:00Z", tipo: "Creada", texto: "Se da de alta.", quien: "Ana", facturaId: null }],
};
const PARA: ParaPeriodica = {
  propuesta: { comercialId: "co1", transportistaId: null, incoterm: null, portes: "NoAplica", observaciones: "Llamar antes", formaPago: { id: "fp1", nombre: "Giro 30 días" } } as ParaPeriodica["propuesta"],
  actividadNegocioId: null, porcentajeIrpf: 15, descuentoProntoPago: 2, recargoEquivalencia: false, usuarios: [{ id: "u1", nombre: "Ana" }, { id: "u2", nombre: "Luis" }],
};
type Cuerpo = { primeraEmision: string; lineas: { descripcion: string | null; precioUnitario: number | null; segunTarifa: boolean }[]; cabecera: { referencia: string | null; observaciones: string | null } };
/** Como lo calcula el servidor: la próxima es la de enero. */
const prever = (c: Cuerpo): PeriodicaPrevista => {
  const base = c.lineas.reduce((t, l) => t + (l.precioUnitario ?? 12), 0);
  const conMarcas = (s: string | null) => s && s.replace("{mes}", "enero").replace("{año}", "2027");
  return {
    factura: { netoLineas: base, base, iva: base * 0.21, recargo: 0, porcentajeIrpf: 0, retencion: 0, total: base * 1.21, impuestos: [{ porcentajeIva: 21, esIgic: false, base, cuotaIva: base * 0.21 }], anadidas: [], vencimientos: [], avisos: [], impedimento: null } as never,
    cuota: { numero: 4, fecha: c.primeraEmision, desde: "2027-01-01", hasta: "2027-01-31" }, textos: c.lineas.map((l) => conMarcas(l.descripcion) ?? ""), referencia: conMarcas(c.cabecera.referencia), observaciones: conMarcas(c.cabecera.observaciones),
    calendario: [{ numero: 4, fecha: "2027-01-01", desde: "2027-01-01", hasta: "2027-01-31", importe: base, cambianPrecios: false }, { numero: 5, fecha: "2027-02-01", desde: "2027-02-01", hasta: "2027-02-28", importe: base * 1.02, cambianPrecios: true }],
    atrasadas: 0,
  };
};

let datos: Record<string, unknown>;
beforeEach(() => {
  permisos.sin = "";
  [get, post, put, del].forEach((f) => f.mockReset());
  const mayorista = { id: "c1", sujetoId: "s1", codigo: "1", nombre: "Mayorista SL", observacionesDocumentos: "Llamar antes" };
  datos = {
    "/facturas-recurrentes": [enLista("r1", { nombre: "Cuota" })], "/facturas-recurrentes/r1": CUOTA, "/facturas-recurrentes/r2": { ...CUOTA, id: "r2" }, "/facturas-recurrentes/nueva": PARA, "/clientes/c1": mayorista,
    "/clientes/buscar": { elementos: [mayorista, { id: "c9", codigo: "9", nombre: "Quizá SL", esPotencial: true }] }, "/productos/buscar": { elementos: [AGUA] }, "/productos/p1": AGUA,
    "/impuestos": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21, recargoEquivalencia: 5.2 }], "/facturas/lista": { hayMas: false, facturas: [facturaEnLista({ id: "f7", numeroCompleto: "FA2026/000007" })] },
    "/comerciales": [{ id: "co1", nombre: "Lucía" }], "/formas-pago": [{ id: "fp1", nombre: "Giro 30 días", medio: "Domiciliacion", activo: true }],
  };
  get.mockImplementation((r: string) => Promise.resolve(datos[r.split("?")[0]] ?? []));
  post.mockImplementation((r: string, c: never) => Promise.resolve(
    r.startsWith("/facturas-recurrentes/prever") ? prever(c) : r === "/precios-venta" ? (c as { lineas: unknown[] }).lineas.map(() => PRECIO) : r === "/facturas-recurrentes" ? { ...CUOTA, id: "r2" }
      : r.endsWith("/emitir") ? { facturaId: "f8", numero: "FA2026/000008", avisos: ["No se ha podido mandar por correo."] } : r.startsWith("/facturas-recurrentes/r1/") ? CUOTA : []));
  put.mockImplementation((_: string, c: { nombre: string }) => Promise.resolve({ ...CUOTA, nombre: c.nombre }));
  del.mockResolvedValue(undefined);
});
function montar(ruta = "/facturas-recurrentes") {
  const router = createMemoryRouter([{ path: "/facturas-recurrentes/:id?", element: <FacturasRecurrentes /> }, { path: "*", element: <p>Otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const escribir = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const pulsar = (nombre: string | RegExp, en: { getByRole: typeof screen.getByRole } = screen) => fireEvent.click(en.getByRole("button", { name: nombre }));
const enPestana = (nombre: string | RegExp) => fireEvent.click(screen.getByRole("tab", { name: nombre }));
const mandado = (ruta: string, metodo = post) => metodo.mock.calls.filter((c) => c[0] === ruta).pop()?.[1];
const dialogo = async (nombre: string | RegExp, papel = "alertdialog") => within(await screen.findByRole(papel, { name: nombre }));
async function elegir(campo: string, nombre: RegExp) {
  fireEvent.change(await screen.findByLabelText(campo), { target: { value: "a" } });
  fireEvent.mouseDown(await screen.findByRole("option", { name: nombre }));
}
const fila = (nombre: string) => within(screen.getByText(nombre).closest("tr")!);

describe("La lista", () => {
  beforeEach(() => {
    datos["/facturas-recurrentes"] = [
      enLista("a", { nombre: "Alquiler", emisionAutomatica: false, tocaEmitir: true, proximaEmision: "2026-12-01", tocaRevisar: true, proximaRevision: "2027-01-01" }),
      enLista("b", { nombre: "Plazos", maximoFacturas: 12, sinFacturar: 2, enviarPorCorreo: true, periodicidad: "Bimestral" }),
      enLista("c", { nombre: "Tranquila", segunTarifa: true, alMes: 50 }), enLista("d", { nombre: "Parada", activa: false, estado: "Pausada", alMes: 500 }),
      enLista("e", { nombre: "Acabada", activa: false, estado: "Terminada" }), enLista("f", { nombre: "Sin permiso de riesgo", ultimoFallo: "Pasa de su límite de riesgo." }),
    ];
  });

  it("dice cómo va cada una y lo que falta por hacer", async () => {
    montar();
    expect(await screen.findByText("Alquiler")).toBeInTheDocument();
    expect(fila("Alquiler").getByText("Pendiente de emitir")).toBeInTheDocument();
    expect(fila("Alquiler").getByText("Revisión de precios pendiente")).toBeInTheDocument();
    expect(fila("Parada").getByText("Pausada")).toBeInTheDocument();
    expect(fila("Alquiler").getByText("Manual")).toBeInTheDocument();
    expect(fila("Plazos").getByText("Emitidas: 3 de 12")).toBeInTheDocument();
    expect(fila("Plazos").getByText("2 sin facturar")).toBeInTheDocument();
    expect(fila("Plazos").getByText("Bimestral")).toBeInTheDocument();
    expect(fila("Tranquila").getByText("Vigentes")).toBeInTheDocument();
    expect(fila("Sin permiso de riesgo").getByText("Pasa de su límite de riesgo.")).toBeInTheDocument();
    // Lo que se factura al mes: la parada no cuenta.
    expect(screen.getByText("Totales").closest("tr")).toHaveTextContent("350,00 €");
    expect(screen.queryByText("Acabada")).toBeNull();
    pulsar("Pendientes 3");
    expect(screen.queryByText("Tranquila")).toBeNull();
    pulsar(/^Mostrando las pendientes/);
    pulsar(/^Incluir terminadas/);
    expect(screen.getByText("Acabada")).toBeInTheDocument();
  });

  it("emite las que tocan y dice las que no han podido salir", async () => {
    post.mockResolvedValue({ emitidas: 0, facturasCreadas: [], omitidas: ["«Alquiler»: Pasa de su límite de riesgo."], avisos: [] });
    montar();
    await screen.findByText("Alquiler");
    pulsar("Emitir las pendientes 1");
    pulsar(/^Emitir/, await dialogo(/Emitir/));
    await waitFor(() => expect(mandado("/facturas-recurrentes/procesar")).toEqual({ ids: ["a"] }));
    expect(await screen.findByText("«Alquiler»: Pasa de su límite de riesgo.")).toBeInTheDocument();
    pulsar("Entendido");
    expect(screen.queryByText("«Alquiler»: Pasa de su límite de riesgo.")).toBeNull();
  });

  it("revisa los precios de varias a la vez", async () => {
    post.mockResolvedValue({ revisadas: 1, sin: ["«Tranquila» lleva los precios del día."] });
    montar();
    await screen.findByText("Alquiler");
    fireEvent.click(screen.getByLabelText("Seleccionar Alquiler"));
    fireEvent.click(screen.getByLabelText("Seleccionar Tranquila"));
    pulsar("Revisar los precios", within(screen.getByRole("toolbar", { name: "Con las seleccionadas" })));
    const d = await dialogo("Revisar los precios de 2 facturas periódicas", "dialog");
    pulsar("Cambiar los precios", d);
    expect(await d.findByText("Indica la variación de precios, o 0 si no cambian.")).toBeInTheDocument();
    escribir(/^Variación, %/, "2.5");
    pulsar("Cambiar los precios", d);
    await waitFor(() => expect(mandado("/facturas-recurrentes/revisar")).toEqual({ porcentaje: 2.5, proxima: null, ids: ["a", "c"] }));
    expect(await screen.findByText("Precios revisados. «Tranquila» lleva los precios del día.")).toBeInTheDocument();
  });

  it("pausa y reanuda las elegidas, y dice la que no ha podido", async () => {
    post.mockImplementation((r: string) => (r === "/facturas-recurrentes/c/estado" ? Promise.reject(new Error("Sin permiso.")) : Promise.resolve({})));
    montar();
    await screen.findByText("Tranquila");
    for (const nombre of ["Plazos", "Tranquila", "Parada"]) fireEvent.click(screen.getByLabelText(`Seleccionar ${nombre}`));
    const barra = () => within(screen.getByRole("toolbar", { name: "Con las seleccionadas" }));
    pulsar("Pausar", barra());
    expect(await screen.findByText("«Tranquila»: Sin permiso.")).toBeInTheDocument();
    expect(screen.getByText("Pausada.")).toBeInTheDocument();
    expect(mandado("/facturas-recurrentes/b/estado")).toEqual({ activa: false });
    expect(mandado("/facturas-recurrentes/d/estado")).toBeUndefined();
    fireEvent.click(screen.getByLabelText("Seleccionar Parada"));
    pulsar("Reanudar", barra());
    await waitFor(() => expect(mandado("/facturas-recurrentes/d/estado")).toEqual({ activa: true }));
    expect(await screen.findByText("Facturación reanudada.")).toBeInTheDocument();
  });

  it("quien no puede facturar solo la mira", async () => {
    permisos.sin = "factura.emitir";
    montar();
    await screen.findByText("Alquiler");
    expect(screen.queryByRole("button", { name: /Nueva factura periódica|Emitir las pendientes|Pausar/ })).toBeNull();
    expect(screen.queryByLabelText("Seleccionar Alquiler")).toBeNull();
  });
});

describe("La ficha", () => {
  it("se da de alta con lo del cliente, un artículo al precio del día y algo escrito con lo que cambia cada vez", async () => {
    const router = montar();
    fireEvent.click(await screen.findByRole("button", { name: "+ Nueva factura periódica" }));
    pulsar("Crear");
    expect(await screen.findByText("Selecciona el cliente de facturación.")).toBeInTheDocument();
    await elegir("Cliente", /Quizá SL/);
    expect(await screen.findByText(/es un cliente potencial/)).toBeInTheDocument();
    await elegir("Cliente", /Mayorista SL/);
    await screen.findByRole("button", { name: "Línea sin artículo" });
    pulsar("Crear");
    expect(await screen.findByText("Indica un nombre.")).toBeInTheDocument();
    escribir(/^Nombre/, " Agua y cuota ");
    await elegir("Añadir un artículo", /Agua 1L/);
    expect(await screen.findByText("Tarifa Mayorista")).toBeInTheDocument();
    expect(screen.getByLabelText("Retención de IRPF, %")).toHaveValue(15);
    expect(screen.getByText(/^Según cliente: 2\s?%$/)).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Precio de Agua 1L en cada factura"), { target: { value: "tarifa" } });
    expect(screen.getByLabelText("Precio de Agua 1L")).toBeDisabled();
    pulsar("Línea sin artículo");
    escribir("Descripción de la línea 2", "Cuota de ");
    pulsar("El mes");
    expect(screen.getByLabelText("Descripción de la línea 2")).toHaveValue("Cuota de {mes}");
    expect(screen.queryByRole("button", { name: "Número de cuotas" })).toBeNull();
    pulsar("Crear");
    expect(await screen.findByText("Indica el precio de «Cuota de {mes}».")).toBeInTheDocument();
    escribir(/^Precio de Cuota de/, "50");
    expect(await screen.findByText("En la próxima: «Cuota de enero»")).toBeInTheDocument();
    expect(await screen.findByText(/^La 4, del .*\. Resultado:$/)).toBeInTheDocument();

    enPestana("Calendario y precios");
    escribir("Finalización", "veces");
    pulsar("Crear");
    expect(await screen.findByText("Indica el número de facturas.")).toBeInTheDocument();
    escribir(/^Número total de facturas/, "12");
    escribir("Anual", "Porcentaje");
    escribir(/^Variación, %/, "2");
    expect(within(await screen.findByRole("table", { name: "Las siguientes facturas" })).getByText("Precios nuevos")).toBeInTheDocument();
    enPestana("Emisión y cobro");
    fireEvent.click(screen.getByLabelText("Enviar por correo al emitir"));
    expect(screen.getByLabelText("Avisar a")).toHaveDisplayValue("Usuario de alta");
    expect(screen.getByRole("option", { name: "Según cliente · Giro 30 días" })).toBeInTheDocument();
    enPestana("Referencia y notas");
    expect(screen.getByText("Ahora: «Llamar antes»")).toBeInTheDocument();
    pulsar("Crear");
    await waitFor(() => expect(mandado("/facturas-recurrentes")).toMatchObject({
      nombre: "Agua y cuota", clienteId: "c1", periodicidad: "Mensual", primeraEmision: hoyIso(), periodo: "Corriente", fechaFin: null, maximoFacturas: 12, porcentajeIrpf: 15, revision: "Porcentaje", revisionPorcentaje: 2,
      emisionAutomatica: true, enviarPorCorreo: true, responsableId: null, cargosDeLaEmpresa: true, cabecera: { formaPagoId: null, descuentoProntoPago: null, observaciones: null, portes: null, incoterm: null },
      lineas: [{ productoId: "p1", segunTarifa: true, precioUnitario: null, porcentajeDescuento: null }, { productoId: null, descripcion: "Cuota de {mes}", segunTarifa: false, precioUnitario: 50 }],
    }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/facturas-recurrentes/r2"));
    expect(screen.getByText("Factura periódica creada.")).toBeInTheDocument();
  });

  it("lo que se cambia se guarda antes de emitir, y se ve la factura que ha salido", async () => {
    datos["/facturas-recurrentes/r1"] = { ...CUOTA, emisionAutomatica: false, toca: { numero: 5, fecha: "2026-12-01", desde: "2026-12-01", hasta: "2026-12-31" }, ultimaCuota: 3 };
    put.mockImplementation((_: string, c: { nombre: string }) => Promise.resolve({ ...(datos["/facturas-recurrentes/r1"] as FacturaPeriodica), nombre: c.nombre }));
    montar("/facturas-recurrentes/r1");
    expect(await screen.findByText("Pendiente de emitir la factura del 01/12/2026.")).toBeInTheDocument();
    escribir(/^Nombre/, "Cuota nueva");
    pulsar("Emitir la del 01/12/2026");
    const d = await dialogo("Emitir la del 01/12/2026");
    expect(put).toHaveBeenCalledWith("/facturas-recurrentes/r1", expect.objectContaining({ nombre: "Cuota nueva" }));
    expect(d.getByText(/del periodo 01\/12\/2026 – 31\/12\/2026/)).toHaveTextContent("La anterior queda sin facturar");
    pulsar("Emitir la factura", d);
    expect(await screen.findByText("Factura FA2026/000008 emitida.")).toBeInTheDocument();
    expect(screen.getByText("No se ha podido mandar por correo.")).toBeInTheDocument();
    expect(post).toHaveBeenCalledWith("/facturas-recurrentes/r1/emitir", undefined);
  });

  it("dice lo que quedó sin facturar, y se factura o se descarta", async () => {
    datos["/facturas-recurrentes/r1"] = { ...CUOTA, sinFacturar: [{ numero: 1, fecha: "2026-10-01", desde: "2026-10-01", hasta: "2026-10-31" }, { numero: 2, fecha: "2026-11-01", desde: "2026-11-01", hasta: "2026-11-30" }] };
    montar("/facturas-recurrentes/r1?pestana=facturas");
    const tabla = within(await screen.findByRole("table", { name: "Sin facturar" }));
    expect(tabla.getByText("01/10/2026 – 31/10/2026")).toBeInTheDocument();
    fireEvent.click(tabla.getAllByRole("button", { name: "Facturar" })[0]);
    pulsar("Emitir la factura", await dialogo("Facturar la del 01/10/2026"));
    await waitFor(() => expect(mandado("/facturas-recurrentes/r1/emitir")).toEqual({ numero: 1 }));
    await waitFor(() => expect(screen.queryByRole("alertdialog")).toBeNull());
    pulsar("Descartarlas todas");
    pulsar("Descartar", await dialogo("Omitir esas 2"));
    await waitFor(() => expect(mandado("/facturas-recurrentes/r1/descartar")).toEqual({ numeros: [1, 2] }));
  });

  it("enseña sus facturas y lo que ha pasado", async () => {
    montar("/facturas-recurrentes/r1");
    await screen.findByDisplayValue("Cuota");
    expect(screen.queryByRole("button", { name: "Borrar" })).toBeNull(); // Ya ha salido alguna.
    expect(screen.queryByRole("button", { name: "Cambiar" })).toBeNull();
    enPestana("Facturas e historial");
    expect(within(await screen.findByRole("table", { name: "Facturas emitidas" })).getByText("FA2026/000007")).toBeInTheDocument();
    expect(get).toHaveBeenCalledWith("/facturas/lista?recurrenteId=r1");
    const historial = within(screen.getByRole("list", { name: "Historial" })).getAllByRole("listitem");
    expect(historial[0]).toHaveTextContent("AutomáticoSe emite la factura FA2026/000007 del 01/12/2026. Verla");
    expect(historial[1]).toHaveTextContent("AnaSe da de alta.");
  });

  it("se salta, se pausa, se revisan sus precios y se hace otra igual", async () => {
    datos["/facturas-recurrentes/r1"] = { ...CUOTA, maximoFacturas: 12, proximaRevision: "2027-01-01", tocaRevisar: true };
    const router = montar("/facturas-recurrentes/r1");
    await screen.findByDisplayValue("Cuota");
    pulsar("Omitir la próxima");
    const saltar = await dialogo("Omitir la del 01/01/2099");
    expect(saltar.getByText(/Se mantienen 12 facturas/)).toBeInTheDocument();
    pulsar("Saltarla", saltar);
    await waitFor(() => expect(post).toHaveBeenCalledWith("/facturas-recurrentes/r1/saltar", undefined));
    await waitFor(() => expect(screen.queryByRole("alertdialog")).toBeNull());
    pulsar("Pausar");
    await waitFor(() => expect(mandado("/facturas-recurrentes/r1/estado")).toEqual({ activa: false }));
    pulsar("Revisar los precios");
    const d = await dialogo("Revisar los precios de «Cuota»", "dialog");
    pulsar("Cancelar", d);
    pulsar("Duplicar");
    await waitFor(() => expect(router.state.location.search).toBe("?copia=r1"));
    expect(await screen.findByRole("button", { name: "Crear" })).toBeInTheDocument();
  });

  it("la que no ha sacado ninguna se puede borrar", async () => {
    datos["/facturas-recurrentes/r1"] = { ...CUOTA, ultimaCuota: 0, facturasGeneradas: 0 };
    const router = montar("/facturas-recurrentes/r1");
    fireEvent.click(await screen.findByRole("button", { name: "Borrar" }));
    pulsar("Borrar", await dialogo("Borrar «Cuota»"));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/facturas-recurrentes/r1"));
    await waitFor(() => expect(router.state.location.pathname).toBe("/facturas-recurrentes"));
  });

  it("quien no puede facturar la ve sin poder tocar nada", async () => {
    permisos.sin = "factura.emitir";
    montar("/facturas-recurrentes/r1");
    expect(await screen.findByDisplayValue("Cuota")).toBeDisabled();
    expect(screen.queryByRole("button", { name: /Guardar|Pausar|Emitir|Duplicar/ })).toBeNull();
    expect(post).not.toHaveBeenCalledWith(expect.stringContaining("/prever"), expect.anything());
  });
});

describe("Lo que se manda", () => {
  const cargo = (mas: Partial<DatosCargo> = {}) => ({ concepto: "Gestión", valor: 3, codigoIva: "IVA21", calculo: "Fijo", esAbono: false, destino: "Aparte", reparto: "Importe", base: "Neto", porDefecto: true, ...mas }) as DatosCargo;

  it("una guardada vuelve a mandarse igual", () => {
    const suya: FacturaPeriodica = {
      ...CUOTA, diaDelMes: 31, proximaEmision: "2027-02-28", fechaFin: "2027-12-31", responsableId: null, enviarPorCorreo: true, divisa: "USD", cambioAcordado: 1.1, revision: "Porcentaje", revisionPorcentaje: 3, proximaRevision: "2027-06-01",
      cabecera: { serie: "EXP/", incoterm: "", observaciones: "", descuentoProntoPago: 0, portes: "Debidos", comercialId: NINGUNO }, lineas: [linea("Cuota", { servicio: true }), linea("Agua", { productoId: "p1", segunTarifa: true })],
    };
    expect(cuerpoPeriodica("c1", formularioDePeriodica(suya), null)).toMatchObject({
      primeraEmision: "2027-02-28", diaDelMes: 31, fechaFin: "2027-12-31", maximoFacturas: null, revisionPorcentaje: 3, proximaRevision: "2027-06-01", responsableId: NINGUNO, divisa: "USD", cambio: 1.1, cargosDeLaEmpresa: true,
      cabecera: { serie: "EXP/", incoterm: "", observaciones: "", descuentoProntoPago: 0, portes: "Debidos", comercialId: NINGUNO, referencia: null },
      lineas: [{ descripcion: "Cuota", precioUnitario: 100, servicio: true, segunTarifa: false }, { productoId: "p1", segunTarifa: true, precioUnitario: null }],
    });
    // Con cargos propios van los suyos; en lo del cliente, nada.
    expect(cuerpoPeriodica("c1", formularioDePeriodica(CUOTA), [])).toMatchObject({ cargos: [], cabecera: { observaciones: null, incoterm: null, descuentoProntoPago: null } });
  });

  it("los conceptos de una línea se guardan con su puesto y vuelven a ella", () => {
    const suya: FacturaPeriodica = { ...CUOTA, lineas: [linea("Cuota"), linea("Agua")], cargos: [cargo({ concepto: "Portes" }), cargo({ concepto: "Envases", linea: 2 })] };
    const { lineas } = formularioDePeriodica(suya);
    expect(cargosDePeriodica(suya)!.map((c) => c.lineaId ?? null)).toEqual([null, lineas[1].clave]);
    expect(cargosDePeriodica({ cargos: null })).toBeNull();
  });

  it("la copia empieza de cero y no antes de hoy", () => {
    const hoy = hoyIso();
    expect(copiaDePeriodica({ ...CUOTA, proximaEmision: "2020-01-31", diaDelMes: 31, fechaFin: "2020-12-31" })).toMatchObject({ proxima: hoy, diaDelMes: "", termina: "nunca", fechaFin: "", responsableId: null });
    expect(copiaDePeriodica({ ...CUOTA, proximaEmision: masDias(hoy, 10) }).proxima).toBe(masDias(hoy, 10));
  });

  it("los cargos de siempre no se apuntan si nadie los ha tocado", () => {
    expect(sonLosDeSiempre([cargo()], [cargo({ porDefecto: false })])).toBe(true);
    expect(sonLosDeSiempre([cargo({ valor: 4 })], [cargo()])).toBe(false);
    expect(sonLosDeSiempre([], [cargo()])).toBe(false);
    expect(sonLosDeSiempre([], null)).toBe(true);
    // Tampoco los de los artículos de sus líneas; si falta uno, se ha quitado.
    const deLinea = (linea: number) => cargo({ concepto: "Ecotasa", linea });
    expect(sonLosDeSiempre([deLinea(2), cargo(), deLinea(1)], [cargo()], [deLinea(1), deLinea(2)])).toBe(true);
    expect(sonLosDeSiempre([cargo(), deLinea(1)], [cargo()], [deLinea(1), deLinea(2)])).toBe(false);
  });

  it("pregunta por el fin de mes solo cuando hay duda", () => {
    expect(diasPosibles("2027-01-15", "Mensual")).toEqual([]);
    expect(diasPosibles("2027-01-31", "Mensual")).toEqual([]);
    expect(diasPosibles("2027-02-28", "Mensual", "30").map((d) => d.nombre)).toEqual(["El 28", "El 30", "El último del mes"]);
    expect(diasPosibles("2028-02-28", "Mensual")).toEqual([]); // Ese año, el último es el 29.
    expect(diasPosibles("2027-04-30", "Semanal")).toEqual([]);
    expect(periodosDe("Semanal").map((p) => p.nombre)).toEqual(["Sin indicar", "La semana en curso", "La semana anterior", "Una semana desde su fecha", "Una semana hasta su fecha"]);
  });

  it("dice qué falta y en qué pestaña", () => {
    const bien = formularioDePeriodica(CUOTA);
    expect(faltaEnPeriodica(bien)).toBeNull();
    expect(faltaEnPeriodica({ ...formularioPeriodicaVacio(), nombre: "x" })?.mensaje).toBe("Añade al menos una línea.");
    expect(faltaEnPeriodica({ ...bien, lineas: [{ ...bien.lineas[0], descripcion: " " }] })?.mensaje).toBe("Indica la descripción de la línea 1.");
    expect(faltaEnPeriodica({ ...bien, lineas: [{ ...bien.lineas[0], cantidad: 0 }] })?.mensaje).toBe("Indica la cantidad de «Cuota de {mes}».");
    expect(faltaEnPeriodica({ ...bien, termina: "fecha" })).toEqual({ mensaje: "Indica la fecha de finalización.", pestana: "calendario" });
    expect(faltaEnPeriodica({ ...bien, revision: "Avisar", proximaRevision: "" })?.pestana).toBe("calendario");
  });
});
