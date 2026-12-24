import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";

const { get, post, put, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: null } }));

import type { LineaDevolvible, MotivoIncidencia } from "../lib/devolucionesVenta";
import { hoyIso, masDias } from "../lib/hoy";
import type { LineaReclamable, LineaReclamacion, ReclamacionVenta, ResumenReclamacion } from "../lib/reclamacionesVenta";
import { ProveedorToast } from "../lib/toast";
import { DevolucionesVenta } from "./DevolucionesVenta";
import { MotivosIncidencia } from "./MotivosIncidencia";
import { ReclamacionesVenta } from "./ReclamacionesVenta";
import { ResumenReclamaciones } from "./ResumenReclamaciones";

const motivo = (id: string, nombre: string, mas: Partial<MotivoIncidencia> = {}): MotivoIncidencia => ({
  id, codigo: id.toUpperCase(), nombre, paraDevoluciones: false, paraReclamaciones: true, destino: "Almacen", esDeEnvases: false, pideExplicacion: false, esFalta: false, compensacion: null, activo: true, ...mas,
});
const MOTIVOS = [
  motivo("precio", "No está de acuerdo con el precio", { compensacion: "Abono" }), motivo("falta", "Le falta mercancía", { esFalta: true, compensacion: "Reposicion" }),
  motivo("defecto", "Defectuoso", { paraDevoluciones: true, compensacion: "Devolucion" }), motivo("sobra", "Se le mandó de más", { paraDevoluciones: true, paraReclamaciones: false }), motivo("viejo", "Ya no se usa", { activo: false }),
];
const reclamable = (id: string, descripcion: string, mas: Partial<LineaReclamable> = {}): LineaReclamable => ({
  albaranId: "al1", lineaAlbaranId: id, facturaId: null, lineaFacturaId: null, numero: "ALB-7", esTicket: false, fecha: "2026-12-04", productoId: `p-${id}`, descripcion, referenciaCliente: null, mercancia: true, cantidad: 10,
  precioUnitario: 5, porcentajeDescuento: 10, base: 45, divisa: "EUR", facturas: ["FA-3"], facturarANombre: null, reclamaciones: [], ...mas,
});
const RECLAMABLE = {
  clienteId: "c1", clienteNombre: "Frutas Pérez", hayMas: false,
  lineas: [reclamable("l1", "Zumo", { reclamaciones: [{ id: "r9", numero: "RC2026/00009", estado: "Cerrada" }] }), reclamable("l2", "Portes", { mercancia: false, productoId: null, cantidad: 1, base: 20 }), reclamable("l3", "Regalo", { precioUnitario: null, base: 0 })],
};
const linea = (id: string, descripcion: string, mas: Partial<LineaReclamacion> = {}): LineaReclamacion => ({
  id, albaranId: "al1", lineaAlbaranId: `l-${id}`, albaranNumero: "ALB-7", albaranFecha: "2026-12-04", facturaId: null, lineaFacturaId: null, facturaNumero: null, facturaFecha: null, productoId: `p-${id}`, descripcion,
  referenciaCliente: null, mercancia: true, cantidad: 4, vendida: 10, precioUnitario: 5, porcentajeDescuento: 0, codigoIva: "IVA10", lote: "Z-1", importeReclamado: 20, baseVendida: 50, motivoId: null, motivoNombre: null,
  compensacion: null, cantidadReconocida: 0, importeReconocido: 0, cantidadPendiente: 0, importePendiente: 0, ...mas,
});
const ABIERTA: ReclamacionVenta = {
  id: "r1", numeroCompleto: "RC2026/00001", fecha: "2026-12-10", contestarAntesDe: "2026-12-25", estado: "Abierta", clienteId: "c1", clienteNombre: "Frutas Pérez", facturarAId: null, facturarANombre: null, motivoId: "precio",
  motivoNombre: "No está de acuerdo con el precio", descripcion: "Dice que se acordó otro precio", canal: "Telefono", contacto: "Ana, 600 000 000", referencia: null, responsableId: null, responsableNombre: null, notasInternas: null, resolucion: null,
  respuesta: null, fechaResolucion: null, resueltaPor: null, motivoCierre: null, cerradaEn: null, creadaEn: "2026-12-10T09:00:00Z", divisa: "EUR", cambio: 1, reclamado: 40, reconocido: 0, porCompensar: 0, vencida: false, esFalta: false,
  lineas: [linea("a", "Zumo", { lineaAlbaranId: "l1" }), linea("b", "Portes", { lineaAlbaranId: "l2", mercancia: false, productoId: null, cantidad: 1, vendida: 1, precioUnitario: 20, baseVendida: 20, lote: null })],
  compensaciones: [], apuntes: [{ id: "x1", en: "2026-12-10T09:00:00Z", usuario: "Lucía", texto: "La da de alta.", automatico: true }], albaranes: [{ id: "al1", numero: "ALB-7", estado: "Facturado" }], facturas: [], adjuntos: [],
};
const respondida = (id: string, lineas: LineaReclamacion[], mas: Partial<ReclamacionVenta> = {}): ReclamacionVenta => ({
  ...ABIERTA, id, numeroCompleto: `RC2026/0000${id.slice(1)}`, estado: "PorCompensar", resolucion: "Aceptada", respuesta: "Tiene razón: se lo arreglamos.", fechaResolucion: "2026-12-12", resueltaPor: "Lucía", lineas, ...mas,
});
const POR_ABONAR = respondida("r2", [linea("a", "Zumo", { compensacion: "Abono", importeReconocido: 20, importePendiente: 20 })], { reconocido: 20, porCompensar: 20 });
const DE_TODO = respondida("r3", [
  linea("a", "Zumo", { compensacion: "Abono", importeReconocido: 20, importePendiente: 20 }), linea("b", "Agua", { compensacion: "Reposicion", cantidadReconocida: 4, importeReconocido: 20, cantidadPendiente: 4 }),
  linea("c", "Vaso", { compensacion: "Devolucion", cantidadReconocida: 4, importeReconocido: 20, cantidadPendiente: 3, motivoId: "falta", motivoNombre: "Le falta mercancía" }),
], { reconocido: 60, porCompensar: 55, motivoId: "falta", motivoNombre: "Le falta mercancía", esFalta: true });
const resumen = (id: string, mas: Partial<ResumenReclamacion>): ResumenReclamacion => ({
  id, numeroCompleto: `RC2026/0000${id.slice(1)}`, fecha: "2026-12-10", contestarAntesDe: "2026-12-25", vencida: false, clienteId: "c1", clienteNombre: "Frutas Pérez", facturarANombre: null, estado: "Abierta", resolucion: null,
  motivoNombre: "Defectuoso", canal: "Telefono", responsableNombre: "Lucía", referencia: null, descripcion: "Vino hinchado", articulos: "Zumo", reclamado: 40, reconocido: 0, porCompensar: 0, fechaResolucion: null, dias: null, albaranes: ABIERTA.albaranes,
  facturas: [], compensaciones: [], divisa: "EUR", ...mas,
});
const LISTA = [
  resumen("r1", { vencida: true, contestarAntesDe: "2026-12-12" }), resumen("r2", { estado: "PorCompensar", reconocido: 20, porCompensar: 20 }), resumen("r4", { estado: "Anulada", reclamado: 500 }),
  resumen("r5", { estado: "Cerrada", reconocido: 40, compensaciones: [{ documento: "Reposicion", id: "al8", numero: "ALB-8", fecha: "2026-12-13", importe: 20 }, { documento: "Rectificativa", id: "f8", numero: "R-1", fecha: "2026-12-13", importe: 20 }] }),
];
const rectificativa = (factura: string, total: number) => ({ facturas: [factura], prevista: { importes: { base: total, iva: 0, recargo: 0, retencion: 0, total }, impuestos: [], lineas: [{ descripcion: "Reclamación RC2026/00002: Zumo", cantidad: 1, base: total }], avisos: [] } });

let reclamaciones: Record<string, ReclamacionVenta>;
function montar(ruta: string) {
  const router = createMemoryRouter([
    { path: "/reclamaciones/:id?", element: <ReclamacionesVenta /> }, { path: "/devoluciones/:id?", element: <DevolucionesVenta /> }, { path: "/motivos-incidencia", element: <MotivosIncidencia /> },
    { path: "/resumen-reclamaciones", element: <ResumenReclamaciones /> }, { path: "*", element: <p>Otra pantalla</p> },
  ], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
beforeEach(() => {
  permisos.sin = "";
  reclamaciones = { r1: ABIERTA, r2: POR_ABONAR, r3: DE_TODO };
  for (const f of [get, post, put, del, archivo]) f.mockReset();
  archivo.mockResolvedValue(new Blob());
  globalThis.URL.createObjectURL = vi.fn(() => "blob:x");
  globalThis.URL.revokeObjectURL = vi.fn();
  get.mockImplementation((ruta: string) => {
    if (ruta === "/motivos-incidencia") return Promise.resolve(MOTIVOS);
    if (ruta === "/reclamaciones-venta/opciones") return Promise.resolve({ diasParaContestar: 15, responsables: [{ id: "u1", nombre: "Lucía" }, { id: "u2", nombre: "Marcos" }] });
    if (ruta.startsWith("/reclamaciones-venta/reclamable")) return Promise.resolve(RECLAMABLE);
    if (ruta.startsWith("/reclamaciones-venta/resumen")) {
      const g = { id: "p1", nombre: "Zumo", total: 3, sinContestar: 1, aceptadas: 1, rechazadas: 1, reclamado: 80, reconocido: 20, diasMedios: 2.5 };
      return Promise.resolve({ grupos: [g], total: { ...g, id: null, nombre: "", total: 4 } });
    }
    const suya = /^\/reclamaciones-venta\/(r\d)$/.exec(ruta)?.[1];
    if (suya) return Promise.resolve(reclamaciones[suya]);
    if (ruta.startsWith("/reclamaciones-venta")) return Promise.resolve({ reclamaciones: LISTA, hayMas: false });
    if (ruta === "/devoluciones-venta/d1") return new Promise(() => undefined);
    if (ruta.startsWith("/devoluciones-venta/devolvible")) {
      const vaso: LineaDevolvible = {
        albaranId: "al1", lineaAlbaranId: "l-c", facturaId: null, lineaFacturaId: null, numero: "ALB-7", esTicket: false, fecha: "2026-12-04", productoId: "p-c", descripcion: "Vaso", referenciaCliente: null, entregada: 10, devuelta: 8, devolvible: 2,
        porFacturar: 0, precioUnitario: 5, porcentajeDescuento: 0, divisa: "EUR", facturas: ["FA-3"], facturarANombre: null,
      };
      return Promise.resolve({ clienteId: "c1", clienteNombre: "Frutas Pérez", hayMas: false, lineas: [vaso] });
    }
    return Promise.resolve([]);
  });
});
const escribir = (campo: HTMLElement, value: string) => fireEvent.change(campo, { target: { value } });
const enviado = (f: typeof post, ruta: string) => f.mock.calls.find((c) => c[0] === ruta)?.[1];
const pulsar = (nombre: string | RegExp, en = screen as Pick<typeof screen, "getByRole">) => fireEvent.click(en.getByRole("button", { name: nombre }));

describe("La lista de reclamaciones", () => {
  it("avisa de las que están fuera de plazo y enlaza con qué se compensó cada una, sin sumar las anuladas", async () => {
    montar("/reclamaciones");
    const fila = (await screen.findByText("RC2026/00001")).closest("tr")!;
    expect(within(fila).getByText("Fuera de plazo desde el 12/12/2026")).toBeInTheDocument();
    expect(within(fila).getByText("Asignada a Lucía")).toBeInTheDocument();
    const cerrada = screen.getByText("RC2026/00005").closest("tr")!;
    expect(within(cerrada).getByRole("button", { name: "ALB-8" })).toBeInTheDocument();
    expect(within(cerrada).queryByText(/25\/12\/2026/)).toBeNull();
    const totales = screen.getByText("Totales").closest("tr")!;
    expect(totales).toHaveTextContent("120,00 €");
    expect(totales).toHaveTextContent("20,00 €");
  });

  it("filtra en el servidor y descarga lo mismo que se ve", async () => {
    montar("/reclamaciones?pendientes=true");
    await screen.findByText("RC2026/00001");
    expect(get).toHaveBeenCalledWith("/reclamaciones-venta?pendientes=true");
    escribir(await screen.findByLabelText("Responsable"), "u2");
    fireEvent.click(screen.getByLabelText("Fuera de plazo"));
    await waitFor(() => expect(get).toHaveBeenCalledWith("/reclamaciones-venta?responsableId=u2&pendientes=true&vencidas=true"));
    expect(within(screen.getByLabelText("Motivo")).queryByText("Se le mandó de más")).toBeNull();
    pulsar("PDF");
    expect(archivo.mock.calls[0][0]).toBe("/reclamaciones-venta/lista.pdf?responsableId=u2&pendientes=true&vencidas=true");
  });
});

describe("Una reclamación nueva", () => {
  it("dice qué reclama de cada cosa, por cuánto y para cuándo hay que contestarle", async () => {
    post.mockResolvedValue(ABIERTA);
    montar("/reclamaciones/nuevo?albaran=al1");
    const tabla = await screen.findByRole("table", { name: "Líneas reclamables" });
    expect(within(tabla).getByRole("button", { name: "RC2026/00009" })).toBeInTheDocument();
    expect(within(tabla).getByText("Sin precio")).toBeInTheDocument();
    await waitFor(() => expect(screen.getByLabelText("Límite de respuesta")).toHaveValue(masDias(hoyIso(), 15)));
    escribir(screen.getByLabelText(/^Motivo/), "falta");
    escribir(screen.getByLabelText(/Descripción/), "Faltaban dos cajas");
    const cuanto = screen.getByLabelText("Cantidad reclamada de Zumo");
    escribir(cuanto, "2");
    // Lo que valen esas unidades, con su descuento.
    expect(screen.getByLabelText("Importe reclamado de Zumo")).toHaveValue(9);
    expect(screen.getByLabelText("Cantidad reclamada de Zumo")).toBe(cuanto);
    escribir(screen.getByLabelText("Cantidad reclamada de Portes"), "1");
    escribir(screen.getByLabelText("Importe reclamado de Portes"), "12.5");
    escribir(screen.getByLabelText("Cantidad reclamada de Regalo"), "1");
    expect(screen.queryByLabelText("Importe reclamado de Regalo")).toBeNull();
    expect(screen.getByText(/^Reclama sin impuestos/)).toHaveTextContent("21,50 €");
    escribir(screen.getAllByLabelText("Lote")[0], "Z-1");
    escribir(screen.getAllByLabelText("Motivo de la línea")[1], "precio");
    escribir(screen.getByLabelText("Responsable"), "u1");
    pulsar(/Registrar reclamación/);
    await waitFor(() => expect(post).toHaveBeenCalled());
    const cuerpo = enviado(post, "/reclamaciones-venta");
    // El plazo que se propone lo pone el servidor.
    expect(cuerpo).toMatchObject({ clienteId: "c1", motivoId: "falta", descripcion: "Faltaban dos cajas", contestarAntesDe: null, sinPlazo: false, canal: "Telefono", responsableId: "u1" });
    expect(cuerpo.lineas).toEqual([
      { cantidad: 2, albaranId: "al1", lineaAlbaranId: "l1", facturaId: null, lineaFacturaId: null, importe: null, lote: "Z-1", motivoId: null },
      { cantidad: 1, albaranId: "al1", lineaAlbaranId: "l2", facturaId: null, lineaFacturaId: null, importe: 12.5, lote: null, motivoId: "precio" },
      { cantidad: 1, albaranId: "al1", lineaAlbaranId: "l3", facturaId: null, lineaFacturaId: null, importe: null, lote: null, motivoId: null },
    ]);
    expect(await screen.findByText("Reclamación RC2026/00001 registrada.")).toBeInTheDocument();
  });

  it("puede ser en general, sin nada que se haya llevado y sin plazo, pero hay que decir por qué y qué cuenta", async () => {
    post.mockResolvedValue(ABIERTA);
    montar("/reclamaciones/nuevo?cliente=c1");
    await screen.findByRole("table", { name: "Líneas reclamables" });
    pulsar(/Registrar reclamación/);
    expect(await screen.findByText("Indica el motivo de la reclamación.")).toBeInTheDocument();
    escribir(screen.getByLabelText(/^Motivo/), "precio");
    pulsar(/Registrar reclamación/);
    expect(await screen.findByText("Indica la reclamación del cliente.")).toBeInTheDocument();
    escribir(screen.getByLabelText(/Descripción/), "Le tratan mal en el muelle");
    escribir(screen.getByLabelText("Cantidad reclamada de Zumo"), "11");
    expect(screen.getByText("Entregado: 10")).toBeInTheDocument();
    pulsar(/Registrar reclamación/);
    expect(await screen.findByText("La cantidad de «Zumo» del ALB-7 supera la entregada.")).toBeInTheDocument();
    escribir(screen.getByLabelText("Cantidad reclamada de Zumo"), "");
    escribir(screen.getByLabelText("Límite de respuesta"), "");
    pulsar(/Registrar reclamación/);
    await waitFor(() => expect(post).toHaveBeenCalled());
    expect(enviado(post, "/reclamaciones-venta")).toMatchObject({ clienteId: "c1", sinPlazo: true, lineas: [] });
  });
});

describe("La ficha de la reclamación", () => {
  it("se le contesta diciendo qué se le reconoce de cada línea", async () => {
    post.mockResolvedValue(POR_ABONAR);
    montar("/reclamaciones/r1");
    await screen.findByLabelText("Cantidad reclamada de Zumo");
    await waitFor(() => expect(screen.getByLabelText(/^Motivo(?! de)/)).toHaveValue("precio"));
    pulsar("Contestar");
    const dialogo = await screen.findByRole("dialog", { name: "Contestar RC2026/00001" });
    pulsar("Contestar", within(dialogo));
    expect(await within(dialogo).findByText("Selecciona la resolución.")).toBeInTheDocument();
    expect(within(dialogo).queryByRole("table")).toBeNull();
    fireEvent.click(within(dialogo).getByLabelText("Aceptar la reclamación"));
    const zumo = within(dialogo).getByLabelText("Compensación de Zumo");
    expect(zumo).toHaveValue("Abono");
    expect(within(dialogo).getByLabelText("Importe que se abona de Zumo")).toHaveValue(20);
    // Los portes ni se reponen ni se devuelven.
    expect(within(within(dialogo).getByLabelText("Compensación de Portes")).getAllByRole("option").map((x) => (x as HTMLOptionElement).value)).toEqual(["Nada", "Abono"]);
    escribir(zumo, "Reposicion");
    escribir(within(dialogo).getByLabelText("Cantidad de Zumo"), "3");
    escribir(within(dialogo).getByLabelText("Compensación de Portes"), "Nada");
    escribir(within(dialogo).getByLabelText(/^Respuesta al cliente/), "Se los mandamos mañana");
    pulsar("Contestar", within(dialogo));
    await waitFor(() => expect(post).toHaveBeenCalled());
    expect(enviado(post, "/reclamaciones-venta/r1/resolver")).toEqual({
      acepta: true, respuesta: "Se los mandamos mañana", lineas: [{ lineaId: "a", compensacion: "Reposicion", cantidad: 3, importe: 0 }, { lineaId: "b", compensacion: "Nada", cantidad: 0, importe: 0 }],
    });
    expect(await screen.findByText("Contestada. Pendiente de compensar.")).toBeInTheDocument();
  });

  it("lo escrito se guarda antes de contestar, y un apunte no lo pierde", async () => {
    put.mockResolvedValue({ ...ABIERTA, contacto: "Ana" });
    post.mockResolvedValue({ ...ABIERTA, apuntes: [{ id: "x2", en: "2026-12-11T10:00:00Z", usuario: "Lucía", texto: "Llamo a Ana", automatico: false }, ...ABIERTA.apuntes] });
    montar("/reclamaciones/r1");
    escribir(await screen.findByLabelText(/Persona que reclama/), "Ana");
    fireEvent.click(screen.getByRole("tab", { name: "Seguimiento" }));
    escribir(screen.getByLabelText(/Gestión realizada/), "Llamo a Ana ");
    pulsar("Registrar");
    expect(await within(screen.getByRole("list", { name: "Seguimiento" })).findByText("Llamo a Ana")).toBeInTheDocument();
    expect(post).toHaveBeenCalledWith("/reclamaciones-venta/r1/apuntes", { texto: "Llamo a Ana" });
    fireEvent.click(screen.getByRole("tab", { name: "Reclamación" }));
    expect(screen.getByLabelText(/Persona que reclama/)).toHaveValue("Ana");
    pulsar("Contestar");
    await screen.findByRole("dialog", { name: "Contestar RC2026/00001" });
    expect(enviado(put, "/reclamaciones-venta/r1")).toMatchObject({ contacto: "Ana", contestarAntesDe: "2026-12-25", sinPlazo: false, lineas: [{ cantidad: 4, importe: null, lote: "Z-1" }, { cantidad: 1 }] });
  });

  it("lo que se le abona enseña antes en qué factura o en qué albarán va", async () => {
    const compensada = { ...POR_ABONAR, estado: "Cerrada", porCompensar: 0, lineas: [{ ...POR_ABONAR.lineas[0], importePendiente: 0 }], compensaciones: [{ documento: "Rectificativa", id: "f8", numero: "R-1", fecha: "2026-12-13", importe: 15 }] };
    post.mockImplementation((ruta: string) => Promise.resolve(ruta.endsWith("/prever") ? { rectificativas: [rectificativa("FA-3", -10), rectificativa("FA-4", -5)], enAlbaranes: [{ albaranId: "al1", numero: "ALB-7", importe: 5 }] }
      : { reclamacion: compensada, hechas: compensada.compensaciones, error: null }));
    montar("/reclamaciones/r2");
    expect(await screen.findByText("Tiene razón: se lo arreglamos.")).toBeInTheDocument();
    expect(screen.getByText("Faltan 20,00 €")).toBeInTheDocument();
    // Contestada, lo que reclama ya no se cambia.
    expect(screen.queryByLabelText(/Descripción/)).toBeNull();
    pulsar("Abonar");
    const dialogo = await screen.findByRole("dialog", { name: "Abonar RC2026/00002" });
    expect(await within(dialogo).findByText("FA-3")).toBeInTheDocument();
    expect(within(dialogo).getByText(/está sin facturar/)).toHaveTextContent("5,00 €");
    expect(within(dialogo).getByText(/Se emitirán 2 rectificativas/)).toHaveTextContent("−15,00 €");
    escribir(within(dialogo).getByLabelText("Cantidad a abonar de Zumo"), "15");
    escribir(within(dialogo).getByLabelText("Causa de la corrección"), "Otra");
    pulsar("Abonar", within(dialogo));
    expect(await within(dialogo).findByText("Indica la explicación de la corrección.")).toBeInTheDocument();
    escribir(within(dialogo).getByLabelText(/Explicación en la rectificativa/), "Condiciones");
    pulsar("Abonar", within(dialogo));
    expect(await screen.findByText("Abonada en R-1.")).toBeInTheDocument();
    expect(enviado(post, "/reclamaciones-venta/r2/abonar")).toMatchObject({ lineas: [{ lineaId: "a", importe: 15 }], causa: "Otra", motivo: "Condiciones" });
    expect(within(screen.getByRole("table", { name: "Compensación" })).getByRole("button", { name: "R-1" })).toBeInTheDocument();
    // Lo que ya se ha compensado del todo no se abre ni se anula.
    for (const boton of ["Abonar", "Anular", "Volver a abrir"]) expect(screen.queryByRole("button", { name: boton })).toBeNull();
  });

  it("si hay varias cosas por hacer las ofrece todas, y se repone con un albarán", async () => {
    post.mockResolvedValue({ reclamacion: DE_TODO, hechas: [{ documento: "Reposicion", id: "al8", numero: "ALB-8", fecha: "2026-12-13", importe: 20 }], error: null });
    const router = montar("/reclamaciones/r3");
    await screen.findByRole("button", { name: "Abonar" });
    pulsar("Reponer");
    const dialogo = await screen.findByRole("dialog", { name: "Reponer RC2026/00003" });
    expect(within(dialogo).queryByText("Zumo")).toBeNull();
    escribir(within(dialogo).getByLabelText("Cantidad a enviar de Agua"), "1");
    escribir(within(dialogo).getByLabelText("Lote de Agua"), "A-1");
    fireEvent.click(within(dialogo).getByLabelText("Solo con existencias suficientes"));
    pulsar("Crear albarán", within(dialogo));
    expect(await screen.findByText("Albarán ALB-8 generado.")).toBeInTheDocument();
    expect(enviado(post, "/reclamaciones-venta/r3/reponer")).toMatchObject({ lineas: [{ lineaId: "b", cantidad: 1, lote: "A-1" }], soloSiHay: true, almacenId: null });
    pulsar("Registrar devolución");
    await waitFor(() => expect(router.state.location.pathname + router.state.location.search).toBe("/devoluciones/nuevo?reclamacion=r3"));
  });

  it("se cierra sin compensar lo que falta diciendo por qué, y se vuelve a abrir", async () => {
    post.mockImplementation((ruta: string) => Promise.resolve(ruta.endsWith("/cerrar") ? { ...POR_ABONAR, estado: "Cerrada", motivoCierre: "Lo deja estar", cerradaEn: "2026-12-14T09:00:00Z" } : POR_ABONAR));
    montar("/reclamaciones/r2");
    fireEvent.click(await screen.findByRole("button", { name: "Cerrar sin compensar" }));
    const dialogo = await screen.findByRole("dialog");
    escribir(within(dialogo).getByRole("textbox"), "Lo deja estar");
    pulsar("Cerrar", { getByRole: (_: never, o: never) => within(dialogo).getAllByRole("button", o).pop()! } as never);
    await waitFor(() => expect(post).toHaveBeenCalledWith("/reclamaciones-venta/r2/cerrar", { motivo: "Lo deja estar" }));
    expect(await screen.findByText(/sin compensar el importe pendiente: Lo deja estar/)).toBeInTheDocument();
    pulsar("Volver a abrir");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/reclamaciones-venta/r2/reabrir", undefined));
  });

  it("las fotos se suben al elegirlas; lo que no vale no se manda", async () => {
    const foto = { id: "a1", nombre: "caja.jpg", tipo: "image/jpeg", tamano: 204800, usuario: "Lucía", creadoEn: "2026-12-10T10:00:00Z" };
    post.mockResolvedValue({ ...ABIERTA, adjuntos: [foto] });
    del.mockResolvedValue(ABIERTA);
    montar("/reclamaciones/r1");
    fireEvent.click(await screen.findByRole("tab", { name: "Fotos y documentos" }));
    fireEvent.change(screen.getByLabelText("Seleccionar fotos o documentos"), { target: { files: [new File(["hola"], "caja.jpg", { type: "image/jpeg" }), new File(["x"], "nota.txt", { type: "text/plain" })] } });
    expect(await screen.findByText("«nota.txt» no es una foto ni un PDF.")).toBeInTheDocument();
    expect(post).toHaveBeenCalledTimes(1);
    expect(enviado(post, "/reclamaciones-venta/r1/adjuntos")).toEqual({ nombre: "caja.jpg", contenido: "data:image/jpeg;base64,aG9sYQ==" });
    expect(await screen.findByRole("img", { name: "caja.jpg" })).toBeInTheDocument();
    expect(screen.getByText(/200 KB/)).toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "Fotos y documentos (1)" })).toBeInTheDocument();
    pulsar("Quitar caja.jpg");
    fireEvent.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Quitar" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/reclamaciones-venta/r1/adjuntos/a1"));
    expect(await screen.findByText("Sin fotos ni documentos.")).toBeInTheDocument();
  });

  it("de solo lectura no ofrece nada que cambie", async () => {
    permisos.sin = "factura.emitir";
    montar("/reclamaciones/r1");
    expect(await screen.findByText("Dice que se acordó otro precio")).toBeInTheDocument();
    for (const boton of ["Contestar", "Anular", "Guardar", "Pasar a estudio", "Enviar el acuse de recibo"]) expect(screen.queryByRole("button", { name: boton })).toBeNull();
    pulsar("Hoja interna");
    expect(archivo.mock.calls[0][0]).toBe("/reclamaciones-venta/r1/pdf?interna=true");
  });
});

describe("La devolución que compensa una reclamación", () => {
  it("lleva puesto lo que falta, sin pasar de lo que aún puede devolver, y si no le llegó no entra en el almacén", async () => {
    post.mockResolvedValue({ id: "d1", numeroCompleto: "DV2026/00001" });
    montar("/devoluciones/nuevo?reclamacion=r3");
    expect(await screen.findByLabelText("Cantidad a devolver de Vaso")).toHaveValue(2);
    expect(screen.getByRole("button", { name: "RC2026/00003" })).toBeInTheDocument();
    expect(screen.queryByLabelText(/Pendiente de recibir/)).toBeNull();
    pulsar("Eliminar no recibido");
    await waitFor(() => expect(post).toHaveBeenCalled());
    expect(enviado(post, "/devoluciones-venta")).toMatchObject({ reclamacionId: "r3", motivoId: "falta", recibida: true, lineas: [{ cantidad: 2, lineaAlbaranId: "l-c", destino: "NoVuelve" }] });
  });

  it("si no falta nada por quitar, lo dice y deja hacer otra", async () => {
    montar("/devoluciones/nuevo?reclamacion=r2");
    expect(await screen.findByText("En la reclamación RC2026/00002 no falta nada por devolver.")).toBeInTheDocument();
    expect(screen.getByRole("combobox", { name: /Cliente, o número/ })).toBeInTheDocument();
  });
});

describe("Los motivos y el resumen", () => {
  it("un motivo de reclamación dice cómo se propone compensar y si es porque no llegó", async () => {
    put.mockResolvedValue({});
    montar("/motivos-incidencia");
    const fila = (await screen.findByText("Le falta mercancía")).closest("tr")!;
    expect(within(fila).getByText("Reposición de mercancía")).toBeInTheDocument();
    fireEvent.click(fila);
    const dialogo = await screen.findByRole("dialog", { name: "Le falta mercancía" });
    expect(within(dialogo).getByLabelText(/Mercancía no recibida, sin devolución/)).toBeChecked();
    escribir(within(dialogo).getByLabelText("Compensación propuesta"), "Devolucion");
    pulsar("Guardar", within(dialogo));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/motivos-incidencia/falta", expect.objectContaining({ esFalta: true, compensacion: "Devolucion", paraReclamaciones: true })));
  });

  it("resume por motivo, por artículo…, y se imprime lo que se ve", async () => {
    montar("/resumen-reclamaciones");
    expect(await screen.findByText("1 de 2 contestadas")).toBeInTheDocument();
    expect(screen.getByText("75 %")).toBeInTheDocument();
    expect(screen.getByText("2,5 días de media")).toBeInTheDocument();
    escribir(screen.getByLabelText("Por"), "Articulo");
    expect(await screen.findByRole("button", { name: "Zumo" })).toBeInTheDocument();
    const desde = `${hoyIso().slice(0, 4)}-01-01`;
    pulsar("Imprimir");
    expect(archivo.mock.calls[0][0]).toBe(`/reclamaciones-venta/resumen.pdf?por=Articulo&desde=${desde}`);
  });
});
