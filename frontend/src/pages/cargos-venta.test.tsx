// V1c en React: los cargos y abonos de un documento de venta (aparte, dentro del precio o solo como coste), los que la empresa aplica siempre y su pantalla.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo: vi.fn() } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import { NotaCargos } from "../components/CargosDocumento";
import { cuandoSeAplica, cuerpoCargoDefecto, formularioCargo, type CargoDefecto } from "../lib/cargosDefecto";
import { cargoNuevo, cuantoEs, cuerpoCargos, enOtroAmbito, enTotales, enumerarCargos, partesDetalle, subirCargo, sumanAlPrecio, type CargosPrevistos, type CargoVenta, type DatosCargo } from "../lib/cargosVenta";
import { AlbaranesVenta } from "./AlbaranesVenta";
import { CargosDefecto } from "./CargosDefecto";
import { facturaDePrueba } from "../lib/facturas.fixture";
import { Facturas } from "./Facturas";
import { Presupuestos } from "./Presupuestos";

const cargo = (concepto: string, mas: Partial<DatosCargo> = {}): DatosCargo =>
  ({ concepto, valor: 1, codigoIva: "IVA21", calculo: "Importe", esAbono: false, destino: "Aparte", reparto: "PorImporte", base: "Neto", porDefecto: false, ...mas });
const guardado = (concepto: string, importe: number, mas: Partial<CargoVenta> = {}): CargoVenta => ({ ...cargo(concepto), id: concepto, cantidad: 1, importe, porcentajeIva: 21, ...mas });
const ECOTASA = cargo("Ecotasa", { valor: 0.05, calculo: "PorKilo", destino: "EnElPrecio", porDefecto: true });
const GESTION = cargo("Gestión", { valor: 2, porDefecto: true });

/** Como responde el servidor: cada cargo en el precio suma 0,50 € por unidad; cada uno de coste, 0,10 €; los de aparte, su valor. */
function calcular(d: { lineas: { cantidad: number; precioUnitario: number | null }[]; cargos: DatosCargo[] }): CargosPrevistos {
  const de = (destino: string) => d.cargos.filter((c) => c.destino === destino);
  const lineas = d.lineas.map((l) => {
    // Sin precio puesto a mano, el que le toca al cliente: 3 €.
    const precioUnitario = (l.precioUnitario ?? 3) + de("EnElPrecio").length * 0.5;
    return {
      precioUnitario, base: precioUnitario * l.cantidad, coste: 0,
      cargos: [...de("EnElPrecio").map((c) => ({ concepto: c.concepto, destino: c.destino, porUnidad: 0.5 })), ...de("SoloCoste").map((c) => ({ concepto: c.concepto, destino: c.destino, porUnidad: 0.1 }))],
    };
  });
  const cargos = d.cargos.map((c, i) => ({ ...c, id: `${i}`, cantidad: 1, importe: c.destino === "Aparte" || c.destino === "Suplido" ? (c.esAbono ? -c.valor : c.valor) : d.lineas.reduce((s, l) => s + l.cantidad * 0.5, 0) }));
  const netoLineas = lineas.reduce((s, l) => s + l.base, 0);
  const base = netoLineas + cargos.filter((c) => c.destino === "Aparte").reduce((s, c) => s + c.importe, 0);
  const suplidos = de("Suplido").reduce((s, c) => s + c.valor, 0);
  return { lineas, cargos, netoLineas, totales: { base, iva: base * 0.21, recargo: 0, suplidos, total: base * 1.21 + suplidos, desglose: [] }, avisos: [] };
}
let datos: Record<string, unknown>;
const NARANJA = { id: "p1", nombre: "Naranja", referencia: "N1", precioUnitario: 3, codigoIva: "IVA21", tipo: "Bien" };

beforeEach(() => {
  for (const f of [get, post, put, del]) f.mockReset();
  datos = {
    "/clientes": [{ id: "c1", nombre: "Frutas Pérez" }, { id: "c2", nombre: "Bar Sol" }], "/productos": [NARANJA],
    "/impuestos": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21, recargoEquivalencia: 5.2, clase: "Ordinario" }],
    "/clientes/buscar": { elementos: [{ id: "c1", codigo: "C-1", nombre: "Frutas Pérez" }, { id: "c2", codigo: "C-2", nombre: "Bar Sol" }] }, "/productos/buscar": { elementos: [NARANJA] }, "/productos/p1": NARANJA,
    "/presupuestos/nuevo": { propuesta: { comercialId: null, transportistaId: null, incoterm: null, portes: "NoAplica", observaciones: null, formaPago: null, proximoReparto: null }, diasValidez: 30, abiertos: [] },
    "/presupuestos/x": { id: "x", numeroCompleto: "X-1", clienteId: "c1", clienteNombre: "Frutas Pérez", fecha: "2026-12-01", validez: "2026-12-31", estado: "Borrador", situacion: "Borrador", abierto: true, versiones: [], cabecera: null, lineas: [], cargos: [], total: 0 },
    "/facturas/x": facturaDePrueba({ id: "x" }), "/clientes/c1": { id: "c1", codigo: "C-1", nombre: "Frutas Pérez" },
    "/facturas/nueva": { propuesta: { comercialId: null, transportistaId: null, incoterm: null, portes: "NoAplica", observaciones: null, formaPago: null }, documentos: [], facturas: "TodoJunto", actividadNegocioId: null, porcentajeIrpf: 0, descuentoProntoPago: 0, recargoEquivalencia: false },
    "/ventas/cargos/cliente/c1": [ECOTASA, GESTION], "/ventas/cargos/cliente/c2": [],
  };
  get.mockImplementation((ruta: string) => Promise.resolve(datos[ruta] ?? datos[ruta.split("?")[0]] ?? []));
  post.mockImplementation((ruta: string, cuerpo: never) => Promise.resolve(ruta === "/ventas/cargos/calcular" ? calcular(cuerpo) : ruta === "/precios-venta" ? [] : { id: "x", numeroCompleto: "X-1" }));
  put.mockResolvedValue({ id: "x", numeroCompleto: "X-1" });
});

const poner = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const mandado = (metodo: typeof post, ruta: string) => metodo.mock.calls.filter(([r]) => r === ruta).pop()?.[1] as { cargos: DatosCargo[] | null; omitirCargosDefecto?: boolean; lineas: { precioUnitario: number }[] };
const totales = () => document.querySelector(".totales-documento")!.textContent!.replace(/\u00a0/g, " ");
async function elegir(etiqueta: string | RegExp, nombre: RegExp) {
  poner(etiqueta, "a");
  fireEvent.mouseDown(await screen.findByRole("option", { name: nombre }));
}
async function nuevaFactura() {
  render(<ProveedorToast><RouterProvider router={createMemoryRouter([{ path: "/facturas/:id?", element: <Facturas /> }], { initialEntries: ["/facturas/nuevo"] })} /></ProveedorToast>);
  await screen.findByLabelText("Cliente");
  await elegir("Cliente", /Frutas Pérez/);
  await screen.findByLabelText("Fecha de la factura");
  await elegir("Añadir un artículo", /Naranja/);
  await screen.findByLabelText("Cantidad de Naranja");
  poner("Cantidad de Naranja", "10");
}
async function nuevoPresupuesto(cliente = /Frutas Pérez/) {
  render(<ProveedorToast><RouterProvider router={createMemoryRouter([{ path: "/presupuestos/:id?", element: <Presupuestos /> }], { initialEntries: ["/presupuestos/nuevo"] })} /></ProveedorToast>);
  await screen.findByLabelText("Cliente");
  await elegir("Cliente", cliente);
  await screen.findByLabelText("Válido hasta");
  await elegir("Añadir un artículo", /Naranja/);
  await screen.findByLabelText("Cantidad de Naranja");
  poner("Cantidad de Naranja", "10");
}

describe("Cómo se nombran los cargos y abonos", () => {
  it("dice cuánto son y con cuántos bultos o kilos salen", () => {
    expect(cuantoEs(ECOTASA).replace(/\u00a0/g, " ")).toBe("0,05 € por kilo");
    expect(cuantoEs({ calculo: "Porcentaje", valor: 2.5, esAbono: true }).replace(/\u00a0/g, " ")).toMatch(/^−2,5\s?%$/);
    expect(enTotales(guardado("Envases", 25, { calculo: "PorBulto", cantidad: 10 }))).toBe("Envases (10 bultos)");
    expect(enTotales(guardado("Envases", 2.5, { calculo: "PorBulto", cantidad: 1 }))).toBe("Envases (1 bulto)");
    expect(enTotales(guardado("Portes", 30))).toBe("Portes");
    expect(enumerarCargos([guardado("Ecotasa", 5, ECOTASA), guardado("Seguro", 12)]).replace(/\u00a0/g, " ")).toBe("Ecotasa (0,05 € por kilo), 5,00 €; Seguro, 12,00 €");
  });

  it("la nota de la línea separa lo que sube el precio de lo que solo es coste", () => {
    const { container } = render(<NotaCargos precio={3.4} cargos={[{ concepto: "Ecotasa", destino: "EnElPrecio", porUnidad: 0.5 }, { concepto: "Campaña", destino: "EnElPrecio", porUnidad: -0.1 }, { concepto: "Montaje", destino: "SoloCoste", porUnidad: 0.2 }]} />);
    expect(container.textContent!.replace(/\u00a0/g, " ")).toBe("Precio final 3,40 €: Ecotasa +0,50 € y Campaña −0,10 €. Coste añadido: Montaje +0,20 €.");
    expect(render(<NotaCargos precio={3} cargos={[]} />).container.textContent).toBe("");
    // Donde ya se lee el precio, solo lo que lleva.
    const guardada = render(<NotaCargos cargos={[{ concepto: "Ecotasa", destino: "EnElPrecio", porUnidad: 0.5 }, { concepto: "Montaje", destino: "SoloCoste", porUnidad: 0.2 }]} />);
    expect(guardada.container.textContent!.replace(/\u00a0/g, " ")).toBe("Incluye Ecotasa +0,50 €. Coste añadido: Montaje +0,20 €");
    expect(sumanAlPrecio(3.4, 3)).toBe(0.4);
    expect(sumanAlPrecio(3.4, undefined)).toBe(0);
  });
});

describe("Los cargos y abonos de un documento nuevo", () => {
  it("el presupuesto empieza con los que entran en el precio; los de aparte se anuncian y los pone la factura", async () => {
    await nuevoPresupuesto();
    expect(await screen.findByDisplayValue("Ecotasa")).toBeInTheDocument();
    expect(screen.getByText("Aplicación automática")).toBeInTheDocument();
    expect(screen.queryByDisplayValue("Gestión")).toBeNull();
    expect(screen.getByText(/Se añade al facturar: Gestión/)).toBeInTheDocument();
    await waitFor(() => expect(screen.getByText(/Precio final/).textContent!.replace(/\u00a0/g, " ")).toBe("Precio final 3,50 €: Ecotasa +0,50 €. "));
    expect(totales()).toContain("Base imponible35,00 €");
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(mandado(post, "/presupuestos")).toBeDefined());
    const cuerpo = mandado(post, "/presupuestos");
    expect(cuerpo.lineas[0].precioUnitario).toBeNull(); // El que le toca, sin lo que le suma el cargo.
    expect(cuerpo.cargos).toEqual([ECOTASA]);
    expect(cuerpo.omitirCargosDefecto).toBe(true);
  });

  it("se añade uno a mano, se elige a dónde va y se ve lo que suma; al quitarlo todo vuelve a su sitio", async () => {
    await nuevoPresupuesto(/Bar Sol/);
    fireEvent.click(screen.getByRole("button", { name: "+ Añadir concepto adicional" }));
    poner("Concepto 1", "Portes");
    poner("Valor de Portes", "30");
    await waitFor(() => expect(totales()).toBe("Suma de las líneas30,00 €Portes30,00 €Base imponible60,00 €IVA12,60 €Total72,60 €"));
    // En una línea aparte lleva su IVA; dentro del precio no: va con el de cada artículo y hay que decir cómo se reparte.
    expect(screen.getByLabelText("IVA de Portes")).toBeInTheDocument();
    expect(screen.queryByLabelText("Reparto de Portes")).toBeNull();
    poner("Destino Portes", "EnElPrecio");
    expect(screen.queryByLabelText("IVA de Portes")).toBeNull();
    poner("Reparto de Portes", "PorKilos");
    await waitFor(() => expect(totales()).toContain("Base imponible35,00 €"));
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(mandado(post, "/presupuestos")).toBeDefined());
    expect(mandado(post, "/presupuestos").cargos).toEqual([cargo("Portes", { valor: 30, destino: "EnElPrecio", reparto: "PorKilos" })]);
  });

  it("se dice a quién se le paga, en qué cuenta va y que no cuenta para la comisión", async () => {
    Object.assign(datos, { "/proveedores": [{ id: "v1", codigo: "7", nombre: "Transportes Vega", activo: true }, { id: "v2", nombre: "Eliminado", activo: false }], "/contabilidad/cuentas-articulo": [{ codigo: "759", nombre: "Ingresos por servicios diversos", enPlan: true }] });
    await nuevoPresupuesto(/Bar Sol/);
    fireEvent.click(screen.getByRole("button", { name: "+ Añadir concepto adicional" }));
    poner("Concepto 1", "Portes");
    poner("Valor de Portes", "30");
    fireEvent.click(screen.getByRole("button", { name: "Acreedor, cuenta y comisión de Portes" }));
    await screen.findByRole("option", { name: /Transportes Vega/ });
    expect(screen.queryByRole("option", { name: /Ya no está/ })).toBeNull();
    poner("Acreedor", "v1");
    poner("Cuenta contable", "759001");
    expect(await screen.findByText(/Ingresos por servicios diversos/, { selector: ".nota-campo" })).toBeInTheDocument();
    fireEvent.click(screen.getByLabelText("Computa para la comisión del comercial"));
    // Plegado, se ve lo que tiene.
    fireEvent.click(screen.getByRole("button", { name: "Acreedor, cuenta y comisión de Portes" }));
    expect(screen.getByRole("button", { name: "Acreedor, cuenta y comisión de Portes" })).toHaveTextContent("Para Transportes Vega · cuenta 759001 · sin comisión");
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(mandado(post, "/presupuestos")).toBeDefined());
    expect(mandado(post, "/presupuestos").cargos).toEqual([cargo("Portes", { valor: 30, cuenta: "759001", acreedorId: "v1", sinComision: true })]);
  });

  it("un suplido es lo que se pagó por el cliente: sin IVA ni comisión, detrás de los impuestos y con su justificante", async () => {
    Object.assign(datos, { "/proveedores": [{ id: "v1", nombre: "Gestoría Mar", activo: true }], "/contabilidad/cuentas-suplido": [{ codigo: "555", nombre: "Partidas pendientes de aplicación", enPlan: true }] });
    await nuevoPresupuesto(/Bar Sol/);
    fireEvent.click(screen.getByRole("button", { name: "+ Añadir concepto adicional" }));
    poner("Concepto 1", "Tasas de aduana");
    poner("Valor de Tasas de aduana", "35.5");
    poner("Cálculo de Tasas de aduana", "Porcentaje");
    poner("Concepto adicional: Tasas de aduana", "abono");
    poner("Destino Tasas de aduana", "Suplido");
    // Solo puede ser un importe y un cargo, y se abre lo que falta por decir.
    expect(screen.getByLabelText("Cálculo de Tasas de aduana")).toHaveValue("Importe");
    expect(within(screen.getByLabelText("Cálculo de Tasas de aduana")).getAllByRole("option")).toHaveLength(1);
    expect(screen.getByLabelText("Concepto adicional: Tasas de aduana")).toHaveValue("cargo");
    expect(screen.queryByLabelText("IVA de Tasas de aduana")).toBeNull();
    expect(screen.queryByLabelText("Reparto de Tasas de aduana")).toBeNull();
    expect(screen.queryByLabelText("Computa para la comisión del comercial")).toBeNull();
    expect(screen.getByText("Por defecto, 555 «Partidas pendientes de aplicación»")).toBeInTheDocument();
    poner("Factura o recibo a nombre del cliente", "DUA 26ES0021");
    await screen.findByRole("option", { name: "Gestoría Mar" });
    poner("Acreedor", "v1");
    poner("Cuenta contable", "5550001");
    expect(await screen.findByText(/^Partidas pendientes de aplicación/, { selector: ".nota-campo" })).toBeInTheDocument();
    await waitFor(() => expect(totales()).toMatch(/Base imponible30,00 €.*Suplido: Tasas de aduana \(DUA 26ES0021\)35,50 €Total71,80 €/));
    fireEvent.click(screen.getByRole("button", { name: "Justificante, acreedor y cuenta de Tasas de aduana" }));
    expect(screen.getByRole("button", { name: "Justificante, acreedor y cuenta de Tasas de aduana" })).toHaveTextContent("DUA 26ES0021 · para Gestoría Mar · cuenta 5550001");
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(mandado(post, "/presupuestos")).toBeDefined());
    expect(mandado(post, "/presupuestos").cargos).toEqual([cargo("Tasas de aduana", { valor: 35.5, destino: "Suplido", cuenta: "5550001", acreedorId: "v1", justificante: "DUA 26ES0021" })]);
  });

  it("si pasa a ir dentro del precio, la cuenta ya no se manda", async () => {
    await nuevoPresupuesto(/Bar Sol/);
    fireEvent.click(screen.getByRole("button", { name: "+ Añadir concepto adicional" }));
    poner("Concepto 1", "Portes");
    poner("Valor de Portes", "30");
    fireEvent.click(screen.getByRole("button", { name: "Acreedor, cuenta y comisión de Portes" }));
    poner("Cuenta contable", "759001");
    poner("Destino Portes", "EnElPrecio");
    expect(screen.queryByLabelText("Cuenta contable")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(mandado(post, "/presupuestos")).toBeDefined());
    expect(mandado(post, "/presupuestos").cargos![0].cuenta).toBeUndefined();
  });

  it("se elige uno de los guardados, y se puede poner dos veces", async () => {
    datos["/ventas/cargos/guardados"] = [cargo("Portes urgentes", { valor: 45, cuenta: "759001", acreedorId: "v1", acreedorNombre: "Transportes Vega" }), cargo("Montaje", { valor: 5, calculo: "PorBulto" })];
    await nuevoPresupuesto(/Bar Sol/);
    const guardados = await screen.findByLabelText("Añadir concepto guardado");
    expect(within(guardados).getAllByRole("option").map((o) => o.textContent!.replace(/\u00a0/g, " "))).toEqual(["+ Añadir concepto guardado", "Portes urgentes · 45,00 €", "Montaje · 5,00 € por bulto"]);
    fireEvent.change(guardados, { target: { value: "0" } });
    expect(await screen.findByDisplayValue("Portes urgentes")).toBeInTheDocument();
    expect((guardados as HTMLSelectElement).value).toBe("");
    fireEvent.change(guardados, { target: { value: "0" } });
    expect(await screen.findAllByDisplayValue("Portes urgentes")).toHaveLength(2);
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(mandado(post, "/presupuestos")).toBeDefined());
    expect(mandado(post, "/presupuestos").cargos![0]).toEqual(cargo("Portes urgentes", { valor: 45, cuenta: "759001", acreedorId: "v1" }));
  });

  it("al cambiar de cliente salen los del anterior y se quedan los escritos", async () => {
    await nuevoPresupuesto();
    await screen.findByDisplayValue("Ecotasa");
    fireEvent.click(screen.getByRole("button", { name: "+ Añadir concepto adicional" }));
    poner("Concepto 2", "Descuento de campaña");
    poner("Valor de Descuento de campaña", "5");
    poner("Concepto adicional: Descuento de campaña", "abono");
    poner("Cálculo de Descuento de campaña", "Porcentaje");
    poner("Base de cálculo de Descuento de campaña", "Bruto");
    fireEvent.click(screen.getByRole("button", { name: "Cambiar" }));
    await elegir("Cliente", /Bar Sol/);
    await waitFor(() => expect(screen.queryByDisplayValue("Ecotasa")).toBeNull());
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(mandado(post, "/presupuestos")).toBeDefined());
    expect(mandado(post, "/presupuestos").cargos).toEqual([cargo("Descuento de campaña", { valor: 5, esAbono: true, calculo: "Porcentaje", base: "Bruto" })]);
  });

  it("la factura empieza con todos, y quitar los de siempre los deja fuera", async () => {
    await nuevaFactura();
    expect(await screen.findByDisplayValue("Gestión")).toBeInTheDocument();
    expect(screen.queryByText(/En la factura se añade/)).toBeNull();
    await waitFor(() => expect(mandado(post, "/facturas/prever")).toMatchObject({ cargos: [ECOTASA, GESTION], omitirCargosDefecto: true }));
    expect(screen.getByText(/Precio final/).textContent!.replace(/\u00a0/g, " ")).toBe("Precio final 3,50 €: Ecotasa +0,50 €. ");
    fireEvent.click(screen.getByRole("button", { name: "Quitar Ecotasa" }));
    fireEvent.click(screen.getByRole("button", { name: "Quitar Gestión" }));
    await waitFor(() => expect(mandado(post, "/facturas/prever")).toMatchObject({ cargos: [], omitirCargosDefecto: true }));
    fireEvent.click(screen.getByRole("button", { name: "Emitir factura" }));
    await waitFor(() => expect(mandado(post, "/facturas")).toBeDefined());
    expect(mandado(post, "/facturas")).toMatchObject({ cargos: [], omitirCargosDefecto: true });
  });

  it("si no se pueden saber los del cliente, los pone el servidor", async () => {
    get.mockImplementation((ruta: string) => (ruta.startsWith("/ventas/cargos/") ? Promise.reject(new Error("Sin red")) : Promise.resolve(datos[ruta] ?? datos[ruta.split("?")[0]] ?? [])));
    await nuevoPresupuesto();
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(mandado(post, "/presupuestos")).toBeDefined());
    expect(mandado(post, "/presupuestos")).toMatchObject({ cargos: [], omitirCargosDefecto: false });
  });

  it("enseña por qué no se puede calcular", async () => {
    post.mockImplementation((ruta: string) => (ruta === "/ventas/cargos/calcular" ? Promise.reject(new Error("Falta el peso de «Naranja».")) : Promise.resolve([])));
    await nuevoPresupuesto();
    expect(await screen.findByText("Falta el peso de «Naranja».")).toHaveAttribute("role", "alert");
    expect(totales()).toContain("Base imponible30,00 €");
  });
});

// ------------------------------------------------------------------------------------------- Los de una línea
describe("Los conceptos adicionales de una línea", () => {
  it("se escriben debajo de ella, con su IVA, suman en ella y se mandan con su puesto", async () => {
    await nuevoPresupuesto(/Bar Sol/);
    fireEvent.click(screen.getByRole("button", { name: "Añadir concepto a Naranja" }));
    const suyos = within(await screen.findByRole("group", { name: "Conceptos adicionales de Naranja" }));
    fireEvent.change(suyos.getByLabelText("Concepto 1 de Naranja"), { target: { value: "Envases" } });
    poner("Valor de Envases de Naranja", "5");
    // El IVA es el de su línea mientras no se elija otro, y no hay nada que repartir.
    expect((suyos.getByLabelText("IVA de Envases de Naranja") as HTMLSelectElement).selectedOptions[0].textContent).toBe("Según línea");
    expect(suyos.queryByLabelText(/^Reparto/)).toBeNull();
    expect(within(suyos.getByLabelText("Destino Envases de Naranja")).queryByRole("option", { name: /Suplido/ })).toBeNull();
    await waitFor(() => expect(totales()).toContain("Base imponible35,00 €"));
    expect(totales()).not.toContain("Envases");
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(mandado(post, "/presupuestos")).toBeDefined());
    expect(mandado(post, "/presupuestos").cargos).toMatchObject([{ concepto: "Envases", valor: 5, codigoIva: "", linea: 1, porDefecto: false }]);
  });

  it("pasan al documento entero o a otra línea, y al quitar la suya se van con ella", async () => {
    await nuevoPresupuesto(/Bar Sol/);
    fireEvent.click(screen.getByRole("button", { name: "Añadir concepto a Naranja" }));
    fireEvent.change(await screen.findByLabelText("Concepto 1 de Naranja"), { target: { value: "Envases" } });
    poner("Valor de Envases de Naranja", "5");
    poner("Aplicación de Envases de Naranja", "");
    // Lo que se paga por el cliente es de todo el documento.
    poner("Destino Envases", "Suplido");
    expect(screen.queryByLabelText("Aplicación de Envases")).toBeNull();
    poner("Destino Envases", "Aparte");
    expect(screen.queryByRole("group", { name: "Conceptos adicionales de Naranja" })).toBeNull();
    expect(screen.getByLabelText("Valor de Envases")).toHaveValue(5);
    await waitFor(() => expect(totales()).toContain("Envases5,00 €"));
    const aplicacion = screen.getByLabelText("Aplicación de Envases") as HTMLSelectElement;
    fireEvent.change(aplicacion, { target: { value: [...aplicacion.options].find((o) => o.textContent === "Línea 1: Naranja")!.value } });
    expect(await screen.findByLabelText("Valor de Envases de Naranja")).toHaveValue(5);
    fireEvent.click(screen.getByRole("button", { name: "Quitar Naranja" }));
    await screen.findByText("Sin líneas.");
    expect(screen.queryByDisplayValue("Envases")).toBeNull();
  });

  it("se elige uno de los guardados, y se aplica a esa línea", async () => {
    datos["/ventas/cargos/guardados"] = [cargo("Lavado", { valor: 0.1, calculo: "PorKilo", codigoIva: "IVA21" })];
    await nuevoPresupuesto(/Bar Sol/);
    fireEvent.click(screen.getByRole("button", { name: "Añadir concepto a Naranja" }));
    const guardados = await screen.findByLabelText(/^Concepto guardado/) as HTMLSelectElement;
    fireEvent.change(guardados, { target: { value: [...guardados.options].find((o) => /Lavado/.test(o.textContent!))!.value } });
    expect(await screen.findByLabelText("Valor de Lavado de Naranja")).toHaveValue(0.1);
  });

  const MANIPULADO = cargo("Manipulado", { valor: 0.5, codigoIva: "", calculo: "PorUnidad", destino: "EnElPrecio", porDefecto: true });
  const RESIDUOS = cargo("Residuos", { valor: 1.5, codigoIva: "", porDefecto: true });
  it("los que la empresa aplica siempre a su artículo entran con ella, y los que se quitan no vuelven", async () => {
    Object.assign(datos, { "/ventas/cargos/cliente/c1/articulos": { p1: [MANIPULADO, RESIDUOS] }, "/ventas/cargos/cliente/c2/articulos": { p1: [RESIDUOS] } });
    await nuevaFactura();
    const suyos = within(await screen.findByRole("group", { name: "Conceptos adicionales de Naranja" }));
    expect(suyos.getByDisplayValue("Manipulado")).toBeInTheDocument();
    const enLineas = () => [...mandado(post, "/facturas/prever").cargos!].sort((a, b) => (a.linea ?? 9) - (b.linea ?? 9));
    await waitFor(() => expect(enLineas()).toEqual([{ ...MANIPULADO, linea: 1 }, { ...RESIDUOS, linea: 1 }, ECOTASA, GESTION]));
    fireEvent.click(screen.getByRole("button", { name: "Quitar Manipulado de Naranja" }));
    poner("Cantidad de Naranja", "20");
    await waitFor(() => expect(enLineas()).toEqual([{ ...RESIDUOS, linea: 1 }, ECOTASA, GESTION]));
    // Otra línea del mismo artículo entra con los dos.
    await elegir("Añadir un artículo", /^N1/);
    await waitFor(() => expect(enLineas().map((c) => [c.concepto, c.linea])).toEqual([["Residuos", 1], ["Manipulado", 2], ["Residuos", 2], ["Ecotasa", undefined], ["Gestión", undefined]]));
    fireEvent.click(screen.getByRole("button", { name: "Cambiar" }));
    await elegir("Cliente", /Bar Sol/);
    await waitFor(() => expect(enLineas().map((c) => [c.concepto, c.linea])).toEqual([["Residuos", 1], ["Residuos", 2]]));
  });

  it("el presupuesto lleva los que entran en el precio; los de línea aparte se anuncian", async () => {
    datos["/ventas/cargos/cliente/c2/articulos"] = { p1: [MANIPULADO, RESIDUOS] };
    await nuevoPresupuesto(/Bar Sol/);
    expect(await screen.findByLabelText("Valor de Manipulado de Naranja")).toHaveValue(0.5);
    expect(screen.queryByDisplayValue("Residuos")).toBeNull();
    expect(screen.getByText(/Se añade al facturar: Residuos/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(mandado(post, "/presupuestos")).toBeDefined());
    expect(mandado(post, "/presupuestos")).toMatchObject({ cargos: [{ concepto: "Manipulado", linea: 1, porDefecto: true }], omitirCargosDefecto: true });
  });

  it("si no se pueden saber los de su artículo, los pone el servidor", async () => {
    get.mockImplementation((ruta: string) => (ruta.includes("/articulos") ? Promise.reject(new Error("Sin red")) : Promise.resolve(datos[ruta] ?? datos[ruta.split("?")[0]] ?? [])));
    await nuevoPresupuesto(/Bar Sol/);
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(mandado(post, "/presupuestos")).toBeDefined());
    expect(mandado(post, "/presupuestos").cargos).toMatchObject([{ linea: 1, delArticulo: true }]);
  });

  it("los que no tienen nada escrito, o su línea ya no está, no se mandan", () => {
    const escritos = [{ ...cargoNuevo("", "b"), concepto: "Envases", valor: "2" }, { ...cargoNuevo("", "c"), concepto: "Lavado", valor: "1" }, cargoNuevo("", "a"), { ...cargoNuevo("IVA21"), concepto: "Portes", valor: "9" }];
    expect(cuerpoCargos(escritos, ["a", "b"]).map((c) => [c.concepto, c.linea ?? null])).toEqual([["Envases", 2], ["Portes", null]]);
  });

  it("al pasar a una línea lleva el IVA de ella, y al volver al documento se queda con él", () => {
    const deSiempre = { ...cargoNuevo("IVA21"), concepto: "Lavado", valor: "3", porDefecto: true };
    const deLinea = enOtroAmbito(deSiempre, "a", "", "IVA21");
    expect(deLinea).toMatchObject({ deLinea: "a", codigoIva: "", porDefecto: false });
    expect(enOtroAmbito({ ...deSiempre, codigoIva: "IVA4" }, "a", "", "IVA21")).toMatchObject({ codigoIva: "IVA4" });
    expect(enOtroAmbito(deLinea, undefined, "IVA10", "IVA21")).toMatchObject({ codigoIva: "IVA10" });
    const [a, b, c] = [cargoNuevo("", "x"), cargoNuevo("IVA21"), cargoNuevo("", "x")];
    // Sube dentro de los de su línea, sin mezclarse con los del documento.
    expect(subirCargo([a, b, c], c.clave).map((x) => x.clave)).toEqual([c.clave, b.clave, a.clave]);
  });

  it("de un documento guardado se leen debajo de su línea, y sin tocarlos no hay nada que guardar", async () => {
    const ENVASES = guardado("Envases", 4, { valor: 4, lineaId: "l1", codigoIva: "IVA21" });
    const conSuyo = { ...ALBARAN, base: 42, cargos: [ENVASES, guardado("Portes", 3, { valor: 3 })] };
    Object.assign(datos, { "/albaranes-venta/v1": conSuyo, "/inventario/almacenes": [], "/inventario/disponibilidad/p1": { porAlmacen: [] } });
    const { unmount } = abrirAlbaran("/albaranes/v1");
    expect(await screen.findByLabelText("Valor de Envases de Naranja")).toHaveValue(4);
    expect(screen.queryByText("Cambios sin guardar")).toBeNull();
    unmount();
    datos["/albaranes-venta/v1"] = { ...conSuyo, estado: "Facturado", basePendiente: 0, lineas: [{ ...ALBARAN.lineas[0], cantidadFacturada: 10, pendienteFacturar: 0 }] };
    abrirAlbaran("/albaranes/v1");
    const fila = (await screen.findByText("Envases")).closest("tr")!;
    expect(fila).toHaveClass("concepto-linea");
    expect(fila.previousElementSibling!.textContent).toContain("Naranja");
    expect(totales()).toContain("Suma de las líneas39,00 €Portes3,00 €");
  });
});

// ------------------------------------------------------------------------------------------- Albarán
const ALBARAN = {
  id: "v1", numeroCompleto: "ALB2026/000001", estado: "PendienteFacturar", clienteId: "c1", clienteNombre: "Frutas Pérez", fecha: "2026-12-04", referencia: null, comercialId: null, comercialNombre: null, almacenId: "a1", almacenNombre: "Central",
  direccionEnvio: null, incoterm: null, transportistaId: null, transportistaNombre: null, portes: "NoAplica", matricula: null, conductor: null, fechaSalida: null, fechaLlegada: null, centroCosteId: null, observaciones: null, notasInternas: null,
  bultos: null, pesoKg: null, motivoCierre: null, cerradoEn: null, creadoEn: "2026-12-04T08:00:00Z", base: 38, basePendiente: 38, pedidos: [], presupuestos: [], facturas: [], cartas: [], mencionPlastico: null,
  totales: { base: 38, iva: 7.98, recargo: 0, total: 45.98, desglose: [{ codigoIva: "IVA21", porcentaje: 21, base: 38, cuota: 7.98, porcentajeRecargo: 0, recargo: 0 }] },
  cargos: [guardado("Ecotasa", 5, { ...ECOTASA, porDefecto: false, cantidad: 100 }), guardado("Portes", 3, { valor: 3 })],
  lineas: [{ id: "l1", lineaPedidoId: null, pedidoId: null, productoId: "p1", descripcion: "Naranja", cantidad: 10, precioUnitario: 3.5, precioSinCargos: 3, cargos: [{ concepto: "Ecotasa", destino: "EnElPrecio", porUnidad: 0.5, orden: 1, heredado: false }], porcentajeDescuento: 0, codigoIva: "IVA21", base: 35, cantidadFacturada: 0, pendienteFacturar: 10, lotes: [] }],
};
const abrirAlbaran = (ruta: string) => render(<ProveedorToast><RouterProvider router={createMemoryRouter([{ path: "/albaranes/:id?", element: <AlbaranesVenta /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] })} /></ProveedorToast>);

describe("Los cargos y abonos del albarán", () => {
  beforeEach(() => {
    Object.assign(datos, {
      "/albaranes-venta": { albaranes: [], hayMas: false }, "/albaranes-venta/v1": ALBARAN, "/clientes/c1": { id: "c1", codigo: "C-1", nombre: "Frutas Pérez" }, "/productos/p1": NARANJA,
      "/inventario/almacenes": [{ id: "a1", codigo: "C", nombre: "Central", activo: true, sirveVentas: true }], "/inventario/disponibilidad/p1": { porAlmacen: [] },
    });
  });

  it("al cambiarlo, la línea vuelve a su precio sin cargos y se manda la lista entera", async () => {
    put.mockResolvedValue(ALBARAN);
    abrirAlbaran("/albaranes/v1");
    // Tal como se guardó no hay nada que guardar.
    expect(await screen.findByDisplayValue("Portes")).toBeInTheDocument();
    expect((await screen.findByLabelText(/^Precio de /) as HTMLInputElement).value).toBe("3");
    await waitFor(() => expect(totales()).toBe("Suma de las líneas35,00 €Portes3,00 €Base imponible38,00 €IVA7,98 €Total45,98 €"));
    poner("Valor de Portes", "10");
    await waitFor(() => expect(totales()).toContain("Total54,45 €"));
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(mandado(put, "/albaranes-venta/v1")).toBeDefined());
    const { lineas, cargos } = mandado(put, "/albaranes-venta/v1");
    expect(lineas[0].precioUnitario).toBe(3);
    expect(cargos).toEqual([cargo("Ecotasa", { ...ECOTASA, porDefecto: false }), cargo("Portes", { valor: 10 })]);
  });

  it("guardar no le quita a un cargo su acreedor ni su cuenta, y ya facturado se leen", async () => {
    put.mockResolvedValue(ALBARAN);
    const portes = guardado("Portes", 3, { valor: 3, cuenta: "759001", acreedorId: "v9", acreedorNombre: "Transportes Vega", sinComision: true });
    datos["/albaranes-venta/v1"] = { ...ALBARAN, cargos: [portes] };
    const { unmount } = abrirAlbaran("/albaranes/v1");
    expect(await screen.findByText("Para Transportes Vega · cuenta 759001 · sin comisión")).toBeInTheDocument();
    poner("Valor de Portes", "10");
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(mandado(put, "/albaranes-venta/v1")).toBeDefined());
    expect(mandado(put, "/albaranes-venta/v1").cargos).toEqual([cargo("Portes", { valor: 10, cuenta: "759001", acreedorId: "v9", sinComision: true })]);
    unmount();

    datos["/albaranes-venta/v1"] = { ...ALBARAN, cargos: [portes], estado: "Facturado", basePendiente: 0, lineas: [{ ...ALBARAN.lineas[0], cantidadFacturada: 10, pendienteFacturar: 0 }] };
    abrirAlbaran("/albaranes/v1");
    expect(await screen.findByText("Datos internos: Portes, para Transportes Vega, cuenta 759001, sin comisión.")).toBeInTheDocument();
  });

  it("con algo facturado ya no se cambian: se leen y no se mandan", async () => {
    datos["/albaranes-venta/v1"] = { ...ALBARAN, estado: "FacturadoParcial", lineas: [{ ...ALBARAN.lineas[0], cantidadFacturada: 4, pendienteFacturar: 6 }] };
    abrirAlbaran("/albaranes/v1");
    expect(await screen.findByText(/Incluido en los precios: Ecotasa/)).toBeInTheDocument();
    expect(screen.getByText("Con líneas ya facturadas, los conceptos adicionales no se modifican.")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "+ Añadir concepto adicional" })).toBeNull();
    await waitFor(() => expect(totales()).toContain("Base imponible38,00 €"));
    // Lo que va aparte se calcula con las líneas ya cargadas de lo suyo.
    expect(mandado(post, "/ventas/cargos/calcular")).toMatchObject({ lineas: [{ precioUnitario: 3.5 }], cargos: [{ concepto: "Portes" }] });
  });

  it("ya facturado, el detalle los cuenta en sus líneas y en sus totales", async () => {
    datos["/albaranes-venta/v1"] = { ...ALBARAN, estado: "Facturado", basePendiente: 0, lineas: [{ ...ALBARAN.lineas[0], cantidadFacturada: 10, pendienteFacturar: 0 }] };
    abrirAlbaran("/albaranes/v1");
    expect((await screen.findByText(/^Incluye/)).textContent!.replace(/\u00a0/g, " ")).toBe("Incluye Ecotasa +0,50 €");
    expect(totales()).toContain("Portes3,00 €");
    expect(screen.getByText(/^Incluye Ecotasa/)).toBeInTheDocument();
    // Lo que se aplica siempre al facturar ya no viene a cuento.
    expect(screen.queryByText(/En la factura se añade/)).toBeNull();
  });
});

// ------------------------------------------------------------------------------------------- Los que se aplican siempre
const DE_SIEMPRE: CargoDefecto[] = [
  { ...cargo("Ecotasa", { valor: 0.05, calculo: "PorKilo", destino: "EnElPrecio" }), id: "k1", activo: true, orden: 10, ambito: "Global", tipoClienteDestino: null, clienteDestinoId: null },
  { ...cargo("Montaje", { valor: 40, destino: "SoloCoste", reparto: "PorBultos" }), id: "k2", activo: true, orden: 20, ambito: "Cliente", tipoClienteDestino: null, clienteDestinoId: "c1" },
  { ...cargo("Rappel", { valor: 3, calculo: "Porcentaje", esAbono: true, base: "Bruto" }), id: "k3", activo: false, orden: 30, ambito: "TipoCliente", tipoClienteDestino: "Mayorista", clienteDestinoId: null },
];
describe("La pantalla «Cargos y abonos»", () => {
  const abrir = (ruta: string) => render(<ProveedorToast><RouterProvider router={createMemoryRouter([{ path: "/cargos-abonos/:id?", element: <CargosDefecto /> }, { path: "*", element: <p>otra pantalla</p> }], { initialEntries: [ruta] })} /></ProveedorToast>);
  beforeEach(() => Object.assign(datos, {
    "/parametros/cargos-defecto": DE_SIEMPRE, "/clientes/c1": { id: "c1", codigo: "C-1", nombre: "Frutas Pérez" }, "/clientes/buscar": { elementos: [{ id: "c1", codigo: "C-1", nombre: "Frutas Pérez" }] },
    "/tipos-tercero": [{ id: "t1", nombre: "Mayorista", ambito: "Cliente", activo: true }, { id: "t2", nombre: "Hostelería", ambito: "Ambos", activo: true }],
  }));

  it("la lista dice cuánto son, a dónde van y a quién, y los desactivados se enseñan si se piden", async () => {
    abrir("/cargos-abonos");
    const fila = (texto: string) => screen.getByText(texto).closest("tr")!.textContent!.replace(/\u00a0/g, " ");
    await screen.findByText("Ecotasa");
    expect(fila("Ecotasa")).toContain("0,05 € por kiloIncluido en el precioTodos los clientes");
    await waitFor(() => expect(fila("Montaje")).toContain("40,00 €Solo coste internoRepartido por bultosCliente: Frutas Pérez"));
    expect(screen.queryByText("Rappel")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: /Incluir desactivados/ }));
    expect(fila("Rappel")).toContain("Tipo de cliente: Mayorista");
  });

  it("uno nuevo pregunta solo lo que le toca y se guarda para quien se elija", async () => {
    abrir("/cargos-abonos/nuevo");
    await screen.findByRole("heading", { name: "Nuevo concepto adicional" });
    await waitFor(() => expect((screen.getByLabelText("Orden de aplicación") as HTMLInputElement).value).toBe("40"));
    poner(/^Concepto(?! en)/, "Seguro");
    poner(/^Valor/, "2");
    expect(screen.getByLabelText("Impuesto")).toBeInTheDocument();
    poner("Destino", "EnElPrecio");
    expect(screen.queryByLabelText("Impuesto")).toBeNull();
    expect(screen.getByLabelText("Entre las líneas")).toBeInTheDocument();
    poner("Cálculo", "Porcentaje");
    expect(screen.queryByLabelText("Entre las líneas")).toBeNull();
    poner("Base de cálculo", "Acumulado");
    fireEvent.click(screen.getByRole("tab", { name: "Ámbito" }));
    poner("Aplicación", "TipoCliente");
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    expect(await screen.findByText("Selecciona el tipo de cliente.")).toBeInTheDocument();
    expect(post.mock.calls.filter(([r]) => r === "/parametros/cargos-defecto")).toHaveLength(0);
    poner(/^Tipo de cliente/, "Hostelería");
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(mandado(post, "/parametros/cargos-defecto")).toEqual({
      concepto: "Seguro", valor: 2, calculo: "Porcentaje", esAbono: false, destino: "EnElPrecio", reparto: "PorImporte", base: "Acumulado", codigoIva: "IVA21", orden: 40, productoId: null, familiaId: null, ambito: "TipoCliente", tipoClienteDestino: "Hostelería", clienteDestinoId: null, conceptoEnIdiomas: {},
    }));
  });

  it("se limita a un artículo o a una familia, y entonces su impuesto es el de la línea", async () => {
    datos["/familias"] = [{ id: "f1", nombre: "Cítricos", rutaCompleta: "Fruta › Cítricos", activo: true }];
    abrir("/cargos-abonos/nuevo");
    await screen.findByRole("heading", { name: "Nuevo concepto adicional" });
    poner(/^Concepto(?! en)/, "Ecotasa");
    poner(/^Valor/, "2");
    fireEvent.click(screen.getByRole("tab", { name: "Ámbito" }));
    poner("Alcance", "Articulo");
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    expect(await screen.findByText("Selecciona el artículo.")).toBeInTheDocument();
    await elegir(/^Artículo/, /Naranja/);
    expect(await screen.findByRole("button", { name: "Naranja" })).toHaveClass("enlace");
    poner("Alcance", "Familia");
    poner(/^Familia/, "f1");
    fireEvent.click(screen.getByRole("tab", { name: "Datos" }));
    expect((screen.getByLabelText("Impuesto") as HTMLSelectElement).selectedOptions[0].textContent).toBe("Según línea");
    expect(screen.getByText(/El importe se aplica una vez por línea\./)).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(mandado(post, "/parametros/cargos-defecto")).toMatchObject({ concepto: "Ecotasa", codigoIva: "", productoId: null, familiaId: "f1", ambito: "Global" }));
    // Uno que solo se pone a petición, o un suplido, no es de ningún artículo.
    const suyo = formularioCargo({ ...DE_SIEMPRE[0], productoId: "p1", productoNombre: "Naranja" }, "IVA21");
    expect(cuerpoCargoDefecto({ ...suyo, ambito: "AMano" })).toMatchObject({ productoId: null });
    expect(cuerpoCargoDefecto({ ...suyo, destino: "Suplido" })).toMatchObject({ productoId: null });
  });

  it("un suplido no pregunta por el IVA ni por el justificante, que es de cada documento", async () => {
    abrir("/cargos-abonos/nuevo");
    await screen.findByRole("heading", { name: "Nuevo concepto adicional" });
    poner(/^Concepto(?! en)/, "Tasa de residuos");
    poner(/^Valor/, "5");
    poner("Cálculo", "PorKilo");
    poner("Destino", "Suplido");
    expect(screen.getByLabelText("Cálculo")).toHaveValue("Importe");
    expect(screen.queryByLabelText("Impuesto")).toBeNull();
    expect(screen.queryByLabelText("Entre las líneas")).toBeNull();
    expect(screen.getByText(/Pago por cuenta del cliente/)).toHaveTextContent("Sin IVA, fuera de la base y sumado al total al facturar.");
    fireEvent.click(screen.getByRole("tab", { name: "Acreedor y cuenta" }));
    expect(screen.queryByLabelText("Factura o recibo a nombre del cliente")).toBeNull();
    expect(screen.queryByLabelText("Computa para la comisión del comercial")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(mandado(post, "/parametros/cargos-defecto")).toMatchObject({ concepto: "Tasa de residuos", valor: 5, calculo: "Importe", esAbono: false, destino: "Suplido", ambito: "Global" }));
    // Al cambiarlo a uno normal, lleva el IVA general y no «no sujeto».
    expect(formularioCargo({ ...DE_SIEMPRE[0], destino: "Suplido", codigoIva: "NOSUJETO" }, "IVA21").codigoIva).toBe("");
  });

  it("uno para elegirlo a mano, con su acreedor y su cuenta, no se aplica a nadie", async () => {
    Object.assign(datos, { "/proveedores": [{ id: "v1", nombre: "Transportes Vega", activo: true }] });
    abrir("/cargos-abonos/nuevo");
    await screen.findByRole("heading", { name: "Nuevo concepto adicional" });
    poner(/^Concepto(?! en)/, "Portes urgentes");
    poner(/^Valor/, "45");
    fireEvent.click(screen.getByRole("tab", { name: "Ámbito" }));
    poner("Aplicación", "AMano");
    expect(screen.getByText(/Disponible en «Añadir concepto guardado»/)).toBeInTheDocument();
    fireEvent.click(screen.getByRole("tab", { name: "Acreedor y cuenta" }));
    await screen.findByRole("option", { name: /Transportes Vega/ });
    poner("Acreedor", "v1");
    poner("Cuenta contable", "7590001");
    post.mockImplementation((ruta: string) => (ruta === "/parametros/cargos-defecto" ? Promise.reject(Object.assign(new Error("La cuenta 7590001 no está en el plan."), { codigo: "cargo.cuenta_inexistente" })) : Promise.resolve([])));
    fireEvent.click(screen.getByRole("tab", { name: "Ámbito" }));
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    expect(await screen.findByText("La cuenta 7590001 no está en el plan.")).toBeInTheDocument();
    expect(screen.getByRole("tab", { name: /Acreedor y cuenta/ })).toHaveAttribute("aria-selected", "true");
    expect(mandado(post, "/parametros/cargos-defecto")).toMatchObject({ ambito: "AMano", clienteDestinoId: null, tipoClienteDestino: null, cuenta: "7590001", acreedorId: "v1" });
  });

  it("el de un cliente enseña su nombre y se le puede pasar a otro; se desactiva y se elimina", async () => {
    del.mockResolvedValue(undefined);
    abrir("/cargos-abonos/k2?pestana=a-quien");
    expect(await screen.findByText("Frutas Pérez")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Cambiar" }));
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    expect(await screen.findByText("Selecciona el cliente.")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Desactivar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/parametros/cargos-defecto/k2/activo", { activo: false }));
    expect(await screen.findByText("Desactivado")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Eliminar" }));
    fireEvent.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Eliminar" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/parametros/cargos-defecto/k2"));
  });

  it("explica cuándo se aplica y qué ve el cliente", () => {
    expect(cuandoSeAplica(cargo("x"))).toContain("al facturar");
    expect(cuandoSeAplica(ECOTASA)).toMatch(/Incluido en el precio de cada artículo.*Requiere el peso neto/);
    expect(cuandoSeAplica(cargo("x", { destino: "SoloCoste", calculo: "PorPale" }))).toMatch(/no se repercute al cliente.*Requiere las unidades por palé/);
    expect(cuandoSeAplica({ ...cargo("x"), ambito: "AMano" })).toBe("Línea aparte, con su propio IVA.");
    expect(cuandoSeAplica({ ...ECOTASA, ambito: "AMano" })).toMatch(/^Incluido en el precio de cada artículo/);
    expect(partesDetalle({ destino: "SoloCoste", cuenta: "759", sinComision: true, acreedorId: "v1", acreedorNombre: "Vega" })).toEqual(["para Vega"]);
    expect(cuerpoCargoDefecto({ ...formularioCargo(DE_SIEMPRE[1], "IVA21"), ambito: "Global" })).toMatchObject({ clienteDestinoId: null, tipoClienteDestino: null, orden: 20 });
  });
});
