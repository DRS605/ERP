// V3a: la página de rectificar. Se escribe cómo ha de quedar cada línea, se ve lo que sale y se emite; la original sigue valiendo o la sustituye.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, archivo } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { facturaDePrueba, facturaEnLista } from "../lib/facturas.fixture";
import {
  cuerpoParaPrever, cuerpoRectificar, descuentoPorIva, faltaEnRectificativa, formularioRectificar, metodoRectificar, rutaRectificar, comoEsta,
  type FacturaPorRectificar, type FormularioRectificar, type LineaAnadida, type LineaPorRectificar, type RectificacionPropuesta, type RectificativaPrevista,
} from "../lib/rectificar";
import { hoyIso } from "../lib/hoy";
import { Facturas } from "./Facturas";

const importes = (base: number, iva: number) => ({ base, iva, recargo: 0, retencion: 0, total: Math.round((base + iva) * 100) / 100 });
const linea = (mas: Partial<LineaPorRectificar> = {}): LineaPorRectificar => ({
  id: "l1", productoId: "p1", descripcion: "Saco de pienso", facturada: 10, cantidad: 10, precioUnitario: 20, unidadPrecio: null, precioEnUnidadPrecio: null, factorPrecio: 1, porcentajeDescuento: 0,
  codigoIva: "IVA21", porcentajeIva: 21, base: 200, albaranNumero: "7", entregadoANombre: null, ...mas,
});
const PORTES = linea({ id: "l2", productoId: null, descripcion: "Portes", facturada: 1, cantidad: 1, precioUnitario: 100, base: 100, albaranNumero: null });
const factura = (mas: Partial<FacturaPorRectificar> = {}): FacturaPorRectificar => ({
  id: "f1", numero: "FA2026/000001", tipo: "Ordinaria", fechaEmision: "2026-12-01", emitida: importes(300, 63), importes: importes(300, 63), impuestoPlasticoAparte: false, correcciones: [], lineas: [linea(), PORTES], ...mas,
});
const propuesta = (mas: Partial<RectificacionPropuesta> = {}): RectificacionPropuesta => ({
  clienteId: "c1", clienteNombre: "ACME SL", clienteNif: "B12345674", divisa: "EUR", cambio: 1, porcentajeIrpf: 0, deTicket: false, serie: "R", noSePuedeRehacer: null, facturas: [factura()], ...mas,
});
const LIBROS = factura({ id: "f2", numero: "FA2026/000002", fechaEmision: "2026-12-10", emitida: importes(100, 4), importes: importes(100, 4), lineas: [linea({ id: "l3", descripcion: "Libro", cantidad: 5, facturada: 5, codigoIva: "IVA4", porcentajeIva: 4, base: 100 })] });
const PREVISTA: RectificativaPrevista = {
  serie: "R", tipo: "R1", fechaEmision: "2026-12-24", fechaOperacion: "2026-12-01", fechaDevengo: "2026-12-24", importes: importes(-40, -8.4), antes: importes(300, 63), despues: importes(260, 54.6), diferencia: importes(-40, -8.4),
  impuestos: [], quitaMercancia: true, divisa: "EUR", avisos: ["Se descontarán 48,40 € de lo que falta por cobrar."],
  lineas: [{ descripcion: "Saco de pienso", cantidad: -2, precioUnitario: 20, unidadPrecio: null, precioEnUnidadPrecio: null, porcentajeDescuento: 0, porcentajeIva: 21, base: -40, facturaNumero: null }],
};
const PORCENTAJES: Record<string, number> = { IVA21: 21, IVA10: 10, IVA4: 4 };
const deTipo = (codigo: string) => PORCENTAJES[codigo] ?? 0;
const form = (mas: Partial<FormularioRectificar> = {}): FormularioRectificar => ({ ...formularioRectificar(), causa: "DevolucionMercancia", ...mas });
const anadida = (mas: Partial<LineaAnadida> = {}): LineaAnadida => ({ clave: "n1", productoId: null, referencia: null, facturaId: "", resta: false, descripcion: "Algo", cantidad: "1", precio: "10", descuento: "", codigoIva: "IVA21", ...mas });
const descuento = (mas: Partial<LineaAnadida> = {}) => anadida({ resta: true, descripcion: "Descuento por volumen", codigoIva: "", ...mas });

describe("Lo que se manda al rectificar", () => {
  it("solo va lo que cambia, y de cada línea solo lo que se ha tocado", () => {
    const p = propuesta();
    const como = comoEsta(p.facturas[0].lineas[0], false);
    expect(cuerpoRectificar(form({ escritas: { l1: como, l2: comoEsta(PORTES, false) } }), p, deTipo).lineas).toEqual([]);
    expect(cuerpoRectificar(form({ escritas: { l1: { ...como, cantidad: "8" } } }), p, deTipo)).toMatchObject({ facturaIds: ["f1"], metodo: "Diferencias", causa: "DevolucionMercancia", lineas: [{ lineaId: "l1", cantidad: 8 }] });
    expect(cuerpoRectificar(form({ escritas: { l1: { ...como, precio: "18", descuento: "5", codigoIva: "IVA10" } } }), p, deTipo).lineas).toEqual([{ lineaId: "l1", cantidad: 10, precioUnitario: 18, porcentajeDescuento: 5, codigoIva: "IVA10" }]);
    // Lo que se pactó por kilo se corrige por kilo.
    const porKilo = propuesta({ facturas: [factura({ lineas: [linea({ precioUnitario: 30, unidadPrecio: "kg", precioEnUnidadPrecio: 2, factorPrecio: 15 })] })] });
    expect(cuerpoRectificar(form({ escritas: { l1: { ...comoEsta(porKilo.facturas[0].lineas[0], false), precio: "1.8" } } }), porKilo, deTipo).lineas).toEqual([{ lineaId: "l1", cantidad: 10, precioEnUnidadPrecio: 1.8 }]);
  });

  it("en un ticket se escribe el precio con el IVA dentro y se manda sin él", () => {
    const p = propuesta({ deTicket: true, facturas: [factura({ tipo: "Simplificada", lineas: [linea({ precioUnitario: 1.272727, codigoIva: "IVA10", porcentajeIva: 10 })] })] });
    const como = comoEsta(p.facturas[0].lineas[0], true);
    expect(como.precio).toBe("1.4");
    expect(cuerpoRectificar(form({ escritas: { l1: { ...como, precio: "1.2" } } }), p, deTipo).lineas).toEqual([{ lineaId: "l1", cantidad: 10, precioUnitario: 1.090909 }]);
    expect(cuerpoRectificar(form({ anadidas: [descuento({ precio: "1.1" })] }), p, deTipo).lineas).toEqual([expect.objectContaining({ precioUnitario: -1, codigoIva: "IVA10" })]);
  });

  it("un error se corrige con la factura entera; un acuerdo o una devolución, con lo que cambia", () => {
    const p = propuesta();
    expect((["ErrorImporte", "ErrorIva", "DevolucionMercancia", "DescuentoPosterior", ""] as const).map((causa) => metodoRectificar({ causa, metodo: null }, p))).toEqual(["Sustitucion", "Sustitucion", "Diferencias", "Diferencias", "Diferencias"]);
    expect(metodoRectificar({ causa: "ErrorImporte", metodo: "Diferencias" }, p)).toBe("Diferencias");
    // Con varias, o si ya la han corregido en parte, no hay elección.
    expect(metodoRectificar({ causa: "ErrorImporte", metodo: "Sustitucion" }, propuesta({ facturas: [factura(), LIBROS] }))).toBe("Diferencias");
    expect(metodoRectificar({ causa: "ErrorImporte", metodo: "Sustitucion" }, propuesta({ noSePuedeRehacer: "Ya está corregida." }))).toBe("Diferencias");
    expect(metodoRectificar({ causa: "ErrorDatosCliente", metodo: "Diferencias" }, p)).toBe("Sustitucion");
  });

  it("un descuento sin su IVA se reparte entre los que lleva lo facturado, y en tanto por ciento se calcula con lo que queda", () => {
    const p = propuesta({ facturas: [factura(), LIBROS] });
    expect(descuentoPorIva(descuento({ precio: "50" }), form(), p)).toEqual([{ codigoIva: "IVA21", importe: 37.5 }, { codigoIva: "IVA4", importe: 12.5 }]);
    // Los céntimos que no caben van al último: entre todos suman lo escrito.
    expect(descuentoPorIva(descuento({ precio: "10.01" }), form(), p).map((x) => x.importe)).toEqual([7.51, 2.5]);
    // El 10 % de lo que queda: se devuelven 2 sacos y quedan 260 € al 21 %.
    const devueltos = form({ escritas: { l1: { ...comoEsta(linea(), false), cantidad: "8" } } });
    expect(descuentoPorIva(descuento({ precio: "10", enPorcentaje: true }), devueltos, p)).toEqual([{ codigoIva: "IVA21", importe: 26 }, { codigoIva: "IVA4", importe: 10 }]);
    // De una sola factura, o de un solo IVA.
    expect(descuentoPorIva(descuento({ precio: "10", enPorcentaje: true, facturaId: "f2" }), devueltos, p)).toEqual([{ codigoIva: "IVA4", importe: 10 }]);
    expect(descuentoPorIva(descuento({ precio: "10", enPorcentaje: true, codigoIva: "IVA21" }), devueltos, p)).toEqual([{ codigoIva: "IVA21", importe: 26 }]);
    expect(cuerpoRectificar({ ...devueltos, anadidas: [descuento({ precio: "10", enPorcentaje: true })] }, p, deTipo).lineas.slice(1)).toEqual([
      { descripcion: "Descuento por volumen", productoId: null, facturaId: null, cantidad: 1, precioUnitario: -26, porcentajeDescuento: 0, codigoIva: "IVA21" },
      { descripcion: "Descuento por volumen", productoId: null, facturaId: null, cantidad: 1, precioUnitario: -10, porcentajeDescuento: 0, codigoIva: "IVA4" },
    ]);
  });

  it("dice lo que le falta, y mientras se escribe se calcula con lo que ya está", () => {
    const p = propuesta();
    const falta = (f: FormularioRectificar, de = p) => faltaEnRectificativa(f, de, cuerpoRectificar(f, de, deTipo));
    const devuelto = { l1: { ...comoEsta(linea(), false), cantidad: "8" } };
    expect(falta(form({ causa: "" }))).toBe("Elige por qué se corrige.");
    expect(falta(form({ causa: "Otra", escritas: devuelto }))).toBe("Explica por qué se corrige.");
    expect(falta(form())).toBe("Cambia lo que haga falta en las líneas.");
    expect(falta(form({ anadidas: [descuento({ precio: "" })] }))).toBe("Termina o quita la línea que has empezado a añadir.");
    expect(falta(form({ causa: "ErrorDatosCliente" }), propuesta({ noSePuedeRehacer: "Ya está corregida." }))).toBe("Los datos del cliente solo se corrigen haciendo la factura entera otra vez.");
    expect(falta(form({ anadidas: [anadida({ productoId: "p9" })] }), propuesta({ facturas: [factura(), LIBROS] }))).toBe("Di de qué factura es cada artículo que se añade.");
    expect(falta(form({ anadidas: [anadida({ productoId: "p9", descripcion: "Naranja", precio: "" }), descuento({ clave: "n2", precio: "3", enPorcentaje: true })] }))).toBe("Pon el precio de «Naranja»: el descuento se calcula con él.");
    expect(falta(form({ escritas: devuelto }))).toBe("");
    // Sin cambios todavía no hay nada que calcular; sin la causa, sí.
    const prever = (f: FormularioRectificar) => cuerpoParaPrever(f, p, cuerpoRectificar(f, p, deTipo));
    expect(prever(form())).toBeNull();
    expect(prever(form({ causa: "", escritas: devuelto }))).toMatchObject({ causa: "ErrorImporte", lineas: [{ lineaId: "l1", cantidad: 8 }] });
    expect(prever(form({ causa: "ErrorImporte" }))).toMatchObject({ metodo: "Sustitucion", lineas: [] });
  });
});

let respuestas: Record<string, unknown>;
beforeEach(() => {
  [get, post, put, del, archivo].forEach((f) => f.mockReset());
  respuestas = {
    "/facturas/lista": { hayMas: false, facturas: [facturaEnLista()] }, "/facturas/rectificar/propuesta": propuesta(), "/facturas/f1": facturaDePrueba({ clienteNombre: "ACME SL" }),
    "/impuestos": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21 }, { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10 }, { codigo: "IVA4", nombre: "IVA superreducido", porcentaje: 4 }], "/series": [],
  };
  get.mockImplementation((r: string) => Promise.resolve(respuestas[r] ?? respuestas[r.split("?")[0]] ?? []));
  post.mockImplementation((r: string) => Promise.resolve(r === "/facturas/rectificar/prever" ? PREVISTA : r === "/facturas/rectificar" ? { id: "r1", numeroCompleto: "R2026/000001" } : {}));
  respuestas["/facturas/r1"] = facturaDePrueba({
    id: "r1", numeroCompleto: "R2026/000001", tipo: "Rectificativa", baseImponible: -40, cuotaIva: -8.4, total: -48.4, vuelveMercancia: false,
    rectificacion: { tipo: "R1", causa: "DevolucionMercancia", causaNombre: "Devolución de mercancía", metodo: "Diferencias", facturas: [{ id: "f1", numero: "FA2026/000001", fecha: "2026-12-01", clienteNombre: "ACME SL", cambia: importes(-40, -8.4) }], importe: importes(-40, -8.4) },
  });
});

function montar(ruta = "/facturas/f1/rectificar") {
  const router = createMemoryRouter([{ path: "/facturas/:id?/:accion?", element: <Facturas /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const poner = (etiqueta: string, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const emitir = () => fireEvent.click(screen.getByRole("button", { name: "Emitir rectificativa" }));
const emitida = () => post.mock.calls.find(([r]) => r === "/facturas/rectificar")?.[1];
const normal = (e: Element | null) => (e?.textContent ?? "").replace(/\u00a0/g, " ").replace(/\u2212/g, "-");

describe("La página de rectificar", () => {
  it("se llega desde la factura, se escribe lo que queda, se ve lo que sale y se emite solo con el botón", async () => {
    const router = montar("/facturas/f1");
    fireEvent.click(await screen.findByRole("button", { name: "Rectificar" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/facturas/f1/rectificar"));
    expect(await screen.findByRole("heading", { name: "Rectificar FA2026/000001" })).toBeInTheDocument();
    expect(screen.getByRole("radio", { name: /Solo lo que cambia/ })).toBeChecked();
    expect(screen.getByText(/Todavía no cambia nada/)).toBeInTheDocument();

    emitir();
    expect(await screen.findByText("Elige por qué se corrige.")).toBeInTheDocument();
    poner("Por qué se corrige", "DevolucionMercancia");
    expect(screen.getByLabelText("Clave para Hacienda")).toHaveValue("R1");
    poner("Cantidad de Saco de pienso", "8");
    const tabla = await screen.findByRole("table", { name: "Lo que cambia" });
    expect(within(tabla).getAllByRole("row").map((f) => normal(f)).slice(1)).toEqual(["Base imponible300,00 €260,00 €-40,00 €", "Impuestos63,00 €54,60 €-8,40 €", "Total363,00 €314,60 €-48,40 €"]);
    expect(screen.getByText("Se descontarán 48,40 € de lo que falta por cobrar.")).toBeInTheDocument();
    fireEvent.click(screen.getByLabelText("La mercancía que se quita vuelve al almacén"));

    fireEvent.click(screen.getByRole("tab", { name: "Así sale" }));
    expect(normal(within(screen.getByRole("table", { name: "Líneas de la rectificativa" })).getAllByRole("row")[1])).toBe("Saco de pienso-220,00 €21 %-40,00 €");
    expect(screen.getByText(/en la declaración del 4T de 2026/)).toBeInTheDocument();
    expect(emitida()).toBeUndefined();

    emitir();
    await waitFor(() => expect(router.state.location.pathname).toBe("/facturas/r1"));
    expect(emitida()).toEqual({
      facturaIds: ["f1"], metodo: "Diferencias", lineas: [{ lineaId: "l1", cantidad: 8 }], causa: "DevolucionMercancia", tipo: null, motivo: null, fechaEmision: hoyIso(), serie: null, porcentajeIrpf: null, vuelveMercancia: false, suplidos: [],
    });
    // La que sale dice a cuál corrige y que la mercancía no ha vuelto. Ni se anula ni se rectifica: se corrige la original.
    const nota = (await screen.findByText(/Lleva solo lo que cambia de la factura/)).closest(".aviso");
    expect(normal(nota)).toBe("Lleva solo lo que cambia de la factura FA2026/000001 del 01/12/2026, que por lo demás sigue valiendo. Motivo: Devolución de mercancíaSe declara con la clave R1. La mercancía no ha vuelto al almacén.");
    expect(screen.queryByRole("button", { name: "Rectificar" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Anular…" })).toBeNull();
  });

  it("para hacerla entera se corrigen también las descripciones y la retención", async () => {
    montar();
    await screen.findByRole("heading", { name: "Rectificar FA2026/000001" });
    expect(screen.queryByLabelText("Descripción de Portes")).toBeNull();
    poner("Por qué se corrige", "ErrorImporte");
    expect(screen.getByRole("radio", { name: /La factura entera otra vez/ })).toBeChecked();
    poner("Descripción de Portes", "Portes a Teruel");
    poner("Retención de IRPF, %", "15");
    poner("Clave para Hacienda", "R1");
    emitir();
    await waitFor(() => expect(emitida()).toMatchObject({ metodo: "Sustitucion", tipo: "R1", porcentajeIrpf: 15, lineas: [{ lineaId: "l2", cantidad: 1, descripcion: "Portes a Teruel" }] }));
  });

  it("lo pagado por cuenta del cliente se corrige con la factura, y solo no se corrige por diferencias", async () => {
    const tasas = { id: "s1", concepto: "Tasas de aduana", justificante: "DUA 26ES0021", facturado: 40, importe: 40 };
    respuestas["/facturas/rectificar/propuesta"] = propuesta({ facturas: [factura({ suplidos: [tasas] })] });
    montar();
    const tabla = within(await screen.findByRole("table", { name: "Suplidos de la FA2026/000001" }));
    expect(normal(tabla.getAllByRole("row")[1])).toBe("Tasas de aduanaDUA 26ES0021Quitar");
    poner("Por qué se corrige", "DescuentoPosterior");
    poner("Importe del suplido Tasas de aduana", "30");
    expect(await screen.findByText(/Un suplido no es parte de la venta/)).toBeInTheDocument();
    emitir();
    await waitFor(() => expect(screen.getAllByText(/Un suplido no es parte de la venta/)).toHaveLength(2));
    expect(emitida()).toBeUndefined();

    // Con algo de la venta, sí; y deshacer lo deja como estaba.
    poner("Precio de Portes", "80");
    fireEvent.click(screen.getByRole("button", { name: "Dejar el suplido Tasas de aduana como estaba" }));
    expect(screen.getByLabelText("Importe del suplido Tasas de aduana")).toHaveValue(40);
    fireEvent.click(screen.getByRole("button", { name: "Quitar el suplido Tasas de aduana" }));
    expect(screen.queryByRole("button", { name: "Suplido" })).toBeNull();
    emitir();
    await waitFor(() => expect(emitida()).toMatchObject({ metodo: "Diferencias", lineas: [{ lineaId: "l2", precioUnitario: 80 }], suplidos: [{ suplidoId: "s1", importe: 0 }] }));
  });

  it("al hacerla entera se puede añadir un suplido que faltaba", async () => {
    montar();
    await screen.findByRole("heading", { name: "Rectificar FA2026/000001" });
    poner("Por qué se corrige", "ErrorImporte");
    fireEvent.click(screen.getByRole("button", { name: "Suplido" }));
    poner("Suplido", "Timbre");
    emitir();
    expect(await screen.findByText("Termina o quita el suplido que has empezado a añadir.")).toBeInTheDocument();
    poner("Factura o recibo", " T-1 ");
    poner("Importe", "2");
    emitir();
    await waitFor(() => expect(emitida()).toMatchObject({ metodo: "Sustitucion", lineas: [], suplidos: [{ concepto: "Timbre", justificante: "T-1", importe: 2 }] }));
  });

  it("lo que se quita se puede dejar como estaba, línea a línea o todo", async () => {
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "Quitarlo todo" }));
    expect(screen.getByLabelText("Cantidad de Saco de pienso")).toHaveValue(0);
    expect(screen.queryByRole("button", { name: "Quitarlo todo" })).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Dejar Portes como estaba" }));
    expect(screen.getByLabelText("Cantidad de Portes")).toHaveValue(1);
    fireEvent.click(screen.getByRole("button", { name: "Dejarla como estaba" }));
    expect(screen.getByLabelText("Cantidad de Saco de pienso")).toHaveValue(10);
    fireEvent.click(screen.getByRole("button", { name: "Quitar Portes" }));
    expect(screen.getByLabelText("Cantidad de Portes")).toHaveValue(0);
  });

  it("un descuento por lo comprado en varias facturas se elige, se reparte y sale con una sola rectificativa", async () => {
    respuestas["/facturas/lista"] = { hayMas: false, facturas: [
      facturaEnLista(), facturaEnLista({ id: "f2", numeroCompleto: "FA2026/000002", total: 104 }), facturaEnLista({ id: "f3", numeroCompleto: "FA2026/000003", situacion: "Anulada" }),
      facturaEnLista({ id: "f4", numeroCompleto: "FA2026/000004", divisa: "USD" }), facturaEnLista({ id: "r9", numeroCompleto: "R2026/000009", tipo: "Rectificativa", total: -20 }), facturaEnLista({ id: "t1", numeroCompleto: "T2026/000001", tipo: "Simplificada" }),
    ] };
    montar();
    await screen.findByRole("heading", { name: "Rectificar FA2026/000001" });
    poner("Por qué se corrige", "DescuentoPosterior");
    respuestas["/facturas/rectificar/propuesta"] = propuesta({ noSePuedeRehacer: "Para corregir varias facturas a la vez, la rectificativa solo puede llevar lo que cambia.", facturas: [factura(), LIBROS] });
    fireEvent.click(screen.getByRole("button", { name: "Corregir también otras facturas" }));
    const elegir = within(await screen.findByRole("dialog", { name: "Corregir también otras facturas" }));
    // Ni la que ya está, ni anuladas, ni otra moneda, ni abonos, ni tickets.
    await elegir.findByText("FA2026/000002");
    expect(elegir.getAllByRole("checkbox")).toHaveLength(2);
    fireEvent.click(elegir.getByLabelText("Elegir FA2026/000002"));
    fireEvent.click(elegir.getByRole("button", { name: "Añadir" }));
    expect(await screen.findByRole("heading", { name: "Rectificar 2 facturas" })).toBeInTheDocument();
    expect(get).toHaveBeenCalledWith("/facturas/rectificar/propuesta?ids=f1&ids=f2");
    expect(screen.getByRole("radio", { name: /La factura entera otra vez/ })).toBeDisabled();

    fireEvent.click(screen.getByRole("button", { name: "Un descuento" }));
    poner("Concepto del descuento 1", "Rappel del año");
    poner("Cuánto se descuenta por Rappel del año", "10");
    expect(screen.getByLabelText("Impuesto de Rappel del año")).toHaveDisplayValue("El de cada línea");
    fireEvent.change(screen.getByLabelText("En qué se descuenta Rappel del año"), { target: { value: "%" } });
    expect(normal(screen.getByRole("table", { name: "Líneas que se añaden" }))).toContain("-40,00 €");
    emitir();
    await waitFor(() => expect(emitida()).toMatchObject({ facturaIds: ["f1", "f2"], lineas: [{ facturaId: null, precioUnitario: -30, codigoIva: "IVA21" }, { facturaId: null, precioUnitario: -10, codigoIva: "IVA4" }] }));
  });

  it("los datos del cliente se cambian en su ficha; si ya está corregida en parte, dice cómo hacerlo", async () => {
    montar();
    await screen.findByRole("heading", { name: "Rectificar FA2026/000001" });
    poner("Por qué se corrige", "ErrorDatosCliente");
    expect(screen.getByText(/Sale con los datos que tiene hoy/)).toHaveTextContent("ficha del cliente: corrígelos allí antes de emitirla.");
    expect(screen.getByRole("radio", { name: /Solo lo que cambia/ })).toBeDisabled();
  });

  it("si no se puede corregir, dice por qué", async () => {
    get.mockImplementation((r: string) => (r.startsWith("/facturas/rectificar/propuesta") ? Promise.reject(new Error("La FA2026/000001 está anulada.")) : Promise.resolve(respuestas[r.split("?")[0]] ?? [])));
    const router = montar();
    expect(await screen.findByText("La FA2026/000001 está anulada.")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Cerrar" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/facturas/f1"));
  });

  it("un ticket va con la clave R5 y el precio con su IVA", async () => {
    respuestas["/facturas/rectificar/propuesta"] = propuesta({ deTicket: true, clienteId: null, clienteNombre: "Cliente de contado", facturas: [factura({ tipo: "Simplificada", numero: "T2026/000001", lineas: [linea({ precioUnitario: 1.272727, codigoIva: "IVA10", porcentajeIva: 10 })] })] });
    montar();
    expect(await screen.findByRole("columnheader", { name: "Precio con IVA" })).toBeInTheDocument();
    expect(screen.getByLabelText("Precio de Saco de pienso")).toHaveValue(1.4);
    poner("Por qué se corrige", "DevolucionMercancia");
    expect(screen.getByLabelText("Clave para Hacienda")).toHaveValue("R5");
    expect(screen.getByLabelText("Clave para Hacienda")).toBeDisabled();
    expect(screen.queryByRole("button", { name: "Corregir también otras facturas" })).toBeNull();
  });
});

describe("Una factura corregida", () => {
  it("dice cuál la corrige, en cuánto y lo que queda; no se anula, pero se puede seguir corrigiendo", async () => {
    respuestas["/facturas/f1"] = facturaDePrueba({ correcciones: [{ id: "r1", numero: "R2026/000001", fecha: "2026-12-24", metodo: "Diferencias", cambia: importes(-40, -8.4) }] });
    montar("/facturas/f1");
    const nota = (await screen.findByText(/Corregida en parte/)).closest(".aviso");
    expect(normal(nota)).toBe("Corregida en parte por la R2026/000001 del 24/12/2026, de -48,40 €. Lo demás sigue valiendo.Con todo, quedan 72,60 €.");
    expect(screen.queryByRole("button", { name: "Anular…" })).toBeNull();
    expect(screen.getByRole("button", { name: "Rectificar" })).toBeInTheDocument();
  });

  it("la sustituida lleva a la que ocupa su lugar", async () => {
    respuestas["/facturas/f1"] = facturaDePrueba({ estado: "Rectificada", correcciones: [{ id: "r1", numero: "R2026/000001", fecha: "2026-12-24", metodo: "Sustitucion", cambia: null }] });
    montar("/facturas/f1");
    expect((await screen.findByText(/La sustituye la/)).closest(".aviso")).toHaveTextContent("La sustituye la R2026/000001 del 24/12/2026, que hereda sus vencimientos y sus cobros.");
  });

  it("en la lista se ve qué corrige a qué, y varias del mismo cliente se corrigen juntas", async () => {
    respuestas["/facturas/lista"] = { hayMas: false, facturas: [
      facturaEnLista({ corregidaPor: ["R2026/000001"] }), facturaEnLista({ id: "f2", numeroCompleto: "FA2026/000002" }), facturaEnLista({ id: "f5", numeroCompleto: "FA2026/000005", clienteId: "c2", clienteNombre: "Otro SL" }),
      facturaEnLista({ id: "r1", numeroCompleto: "R2026/000001", tipo: "Rectificativa", corrige: ["FA2026/000001"], total: -48.4 }),
    ] };
    const router = montar("/facturas");
    expect((await screen.findByText("FA2026/000001", { selector: "strong" })).closest("td")).toHaveTextContent("FA2026/000001Corregida por R2026/000001");
    expect(screen.getByText("R2026/000001", { selector: "strong" }).closest("td")).toHaveTextContent("R2026/000001Rectificativa de FA2026/000001");
    const elegir = (n: string) => fireEvent.click(screen.getByLabelText(new RegExp(`${n}$`)));
    elegir("FA2026/000001"); elegir("FA2026/000005");
    expect(screen.queryByRole("button", { name: /Rectificar/ })).toBeNull(); // de dos clientes, no
    elegir("FA2026/000005"); elegir("FA2026/000002");
    respuestas["/facturas/rectificar/propuesta"] = propuesta({ facturas: [factura(), LIBROS] });
    fireEvent.click(screen.getByRole("button", { name: "Rectificar juntas" }));
    expect(await screen.findByRole("heading", { name: "Rectificar 2 facturas" })).toBeInTheDocument();
    expect(`${router.state.location.pathname}${router.state.location.search}`).toBe(rutaRectificar(["f2", "f1"]));
  });
});
