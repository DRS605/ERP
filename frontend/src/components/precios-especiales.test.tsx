import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";

const { get, post, put, del, tienePermiso } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), tienePermiso: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso, empresa: { id: "e1", razonSocial: "Frutas Levante" }, usuario: null, token: null } }));

import { EspecialesArticulo } from "./EspecialesArticulo";
import { PreciosEspeciales } from "./PreciosEspeciales";

const precio = (c: object) => ({ desde: null, hasta: null, cantidadDesde: 0, precio: null, descuento: 0, variacion: 0, vigente: true, proceso: "Manual", actualizadoEn: "2026-01-01T09:00:00Z", ...c });
const linea = (c: object) => ({
  id: "l1", ambito: "Articulo", productoId: "p1", familiaId: null, nombre: "Aceite", codigo: "ACE", familia: null, activo: true, unidad: "ud", precioPor: 1, factor: 1, unidadBase: "ud", precioFicha: 12, coste: 5,
  porcentajeIva: 10, precios: [precio({ precio: 8 })], hoy: { precio: 8, descuento: 0, neto: 8, cantidadDesde: 0, hasta: null, sinIva: 8, conIva: 8.8, margen: 37.5 }, ...c,
});
const hoja = (c: object) => ({
  id: "h1", fechaInicio: null, fechaFin: null, notas: "Contrato 12", divisa: "EUR", preciosConIva: false, permiteCambiarPrecio: true, sumaDescuentos: true, vigente: true, actualizadoEn: "2026-01-01T09:00:00Z",
  precios: [linea({}), linea({ id: "l2", ambito: "Familia", productoId: null, familiaId: "f1", nombre: "Conservas", codigo: "CON", hoy: null, precios: [precio({ descuento: 5 })] })], ...c,
});
const DEL_CLIENTE = { nombre: "Bar Pepe", tarifaId: "t1", tarifa: "Mayorista", delGrupo: hoja({}), deLaEmpresa: null, tipoId: "tc1", tipo: "Horeca", preciosDeSuTipo: 2 };
const ACEITE = { id: "p1", nombre: "Aceite", referencia: "ACE", unidad: "ud", unidades: [], precioUnitario: 12, precioCompra: 5, porcentajeIva: 10 };
const resuelto = (c: object) => ({
  productoId: "p1", precio: 9, precioSinDescuento: 10, descuentoPorcentaje: 10, precioConIva: 9.9, origen: "Tarifa", tarifaId: "t1", tarifaNombre: "Mayorista", ambito: "Articulo", cantidadDesde: 0, hasta: null,
  permiteCambiar: true, faltaCambio: null, sobre: null, ...c,
});
const texto = (e: Element) => e.textContent!.replace(/\u00a0/g, " ");

const deFamilia = (id: string, nombre: string) => ({
  id, clienteId: id, tipoClienteId: null, nombre, codigo: id, divisa: "EUR", preciosConIva: false, soloEmpresa: false, vigente: true,
  linea: linea({ ambito: "Familia", productoId: null, familiaId: "f1", nombre: "Conservas", unidad: "", hoy: null, precios: [precio({ descuento: 5 })] }),
});
let delArticulo: unknown[] = [];

function respuesta(ruta: string): unknown {
  if (ruta === "/precios-especiales?clienteId=c1") return DEL_CLIENTE;
  if (ruta === "/precios-especiales?tipoClienteId=tc1") return { ...DEL_CLIENTE, nombre: "Horeca", tarifaId: null, delGrupo: null, tipoId: null, tipo: null, preciosDeSuTipo: 0 };
  if (ruta === "/productos/p1/precios-especiales") return [
    { id: "h1", clienteId: "c1", tipoClienteId: null, nombre: "Bar Pepe", codigo: "12", divisa: "EUR", preciosConIva: false, soloEmpresa: false, vigente: true, linea: linea({}) },
    { id: "h2", clienteId: null, tipoClienteId: "tc1", nombre: "Horeca", codigo: null, divisa: "EUR", preciosConIva: false, soloEmpresa: true, vigente: false, linea: linea({ precios: [precio({ descuento: 3 })] }) },
    ...delArticulo,
  ];
  if (ruta === "/productos/p1") return ACEITE;
  if (ruta.startsWith("/productos/buscar")) return { elementos: [ACEITE], total: 1 };
  if (ruta.startsWith("/clientes/buscar")) return { elementos: [{ id: "c2", codigo: "20", nombre: "Hotel Mar" }], total: 1 };
  if (ruta.includes("clienteId=c1&cantidad=6")) return resuelto({ precio: 8.55, descuentoPorcentaje: 14.5, precioConIva: 9.41, origen: "Cliente", ambito: "Familia", sobre: "Mayorista", permiteCambiar: false });
  if (ruta.startsWith("/tarifas/resolver-precio")) return resuelto({});
  if (ruta.includes("/historico")) return { total: 0, cambios: [] };
  if (ruta.startsWith("/tipos-tercero")) return [{ id: "tc1", nombre: "Horeca" }];
  return [];
}

beforeEach(() => {
  [get, post, put, del, tienePermiso].forEach((f) => f.mockReset());
  tienePermiso.mockReturnValue(true);
  delArticulo = [];
  get.mockImplementation((ruta: string) => Promise.resolve(respuesta(ruta)));
  put.mockResolvedValue(undefined);
  del.mockResolvedValue(undefined);
});

describe("precios especiales de un cliente", () => {
  it("dice qué va antes, sus reglas y los precios que hay, y los cuenta", async () => {
    const contar = vi.fn();
    render(<PreciosEspeciales dueno={{ clienteId: "c1" }} onContar={contar} />);
    expect(await screen.findByText("Se aplican antes que los de su tipo, Horeca (2), y la tarifa Mayorista.")).toBeTruthy();
    expect(screen.getByText("Su descuento se suma al de la tarifa")).toBeTruthy();
    expect(screen.getByText("Contrato 12")).toBeTruthy();
    expect(texto(screen.getByText("Conservas").closest("tr")!)).toContain("Tarifa −5 %");
    expect(contar).toHaveBeenCalledWith(2);
  });

  it("al poner un descuento enseña cómo queda sobre su tarifa y lo guarda en la empresa elegida", async () => {
    render(<PreciosEspeciales dueno={{ clienteId: "c1" }} />);
    fireEvent.change(await screen.findByLabelText("Valen en"), { target: { value: "una" } });
    expect(screen.getByText("No tiene precios especiales: se le vende con su tarifa.")).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "+ Poner precio" }));
    const dialogo = within(screen.getByRole("dialog", { name: "Poner precio" }));
    fireEvent.change(dialogo.getByLabelText("Artículo"), { target: { value: "ace" } });
    fireEvent.mouseDown(await dialogo.findByRole("option", { name: /Aceite/ }));
    expect(await dialogo.findByText(/Con la tarifa Mayorista/)).toBeTruthy();
    fireEvent.change(dialogo.getByLabelText("Cómo se pone, precio 1"), { target: { value: "Descuento" } });
    expect(dialogo.getByRole("option", { name: "Tarifa menos %" })).toBeTruthy();
    fireEvent.change(dialogo.getByLabelText("Valor, precio 1"), { target: { value: "5" } });
    // 10 € −10 % −5 %
    expect(texto(dialogo.getByLabelText("Valor, precio 1").closest("tr")!)).toContain("8,55 €");
    fireEvent.click(dialogo.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/precios-especiales/precios", {
      clienteId: "c1", soloEmpresa: true, productoId: "p1", familiaId: null, unidad: null, precioPor: 1, precios: [{ desde: null, hasta: null, cantidadDesde: 0, precio: null, descuento: 5, variacion: 0 }],
    }));
  });

  it("se calculan en bloque aunque aún no tenga ninguno en esa empresa", async () => {
    post.mockResolvedValue({ lineas: [], cambian: 0, nuevas: 0, conError: 0, aplicado: false });
    render(<PreciosEspeciales dueno={{ clienteId: "c1" }} />);
    fireEvent.change(await screen.findByLabelText("Valen en"), { target: { value: "una" } });
    fireEvent.click(screen.getByRole("button", { name: "Calcular precios" }));
    const dialogo = within(screen.getByRole("dialog", { name: "Calcular precios" }));
    // Sin precios suyos no hay de los que partir.
    expect(dialogo.queryByRole("option", { name: "El precio que tienen" })).toBeNull();
    fireEvent.click(dialogo.getByRole("button", { name: "Margen de su familia" }));
    expect(dialogo.queryByLabelText(/Margen sobre la venta/)).toBeNull();
    await waitFor(() => expect(post).toHaveBeenCalledWith("/precios-especiales/calcular", {
      clienteId: "c1", soloEmpresa: true, calculo: expect.objectContaining({ partida: "Coste", modo: "MargenFamilia", valor: 0, anadirNuevos: true, previsualizar: true }),
    }));
  });

  it("cambia las reglas y avisa de que los precios no se convierten", async () => {
    render(<PreciosEspeciales dueno={{ clienteId: "c1" }} />);
    fireEvent.click(await screen.findByRole("button", { name: "Cambiar" }));
    const dialogo = within(screen.getByRole("dialog", { name: "Precios especiales en todas las empresas" }));
    fireEvent.change(dialogo.getByLabelText("Hasta"), { target: { value: "2027-12-31" } });
    fireEvent.change(dialogo.getByLabelText("Sus descuentos"), { target: { value: "sustituye" } });
    fireEvent.change(dialogo.getByLabelText("IVA"), { target: { value: "con" } });
    expect(dialogo.getByRole("note").textContent).toContain("no se convierten");
    fireEvent.click(dialogo.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/precios-especiales", {
      clienteId: "c1", soloEmpresa: false, fechaInicio: null, fechaFin: "2027-12-31", notas: "Contrato 12", divisa: "EUR", preciosConIva: true, permiteCambiarPrecio: true, sumaDescuentos: false,
    }));
  });

  it("copia los de otro cliente y dice los que se han quedado como estaban", async () => {
    post.mockResolvedValue({ copiados: 3, yaTenia: 1 });
    render(<PreciosEspeciales dueno={{ clienteId: "c1" }} />);
    fireEvent.click(await screen.findByRole("button", { name: "Copiar de otro" }));
    const dialogo = within(screen.getByRole("dialog"));
    fireEvent.change(dialogo.getByLabelText("Cliente"), { target: { value: "hotel" } });
    fireEvent.mouseDown(await dialogo.findByRole("option", { name: /Hotel Mar/ }));
    fireEvent.click(dialogo.getByRole("button", { name: "Copiar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/precios-especiales/copia", { clienteId: "c1", deClienteId: "c2" }));
    expect(await screen.findByText("Copiados 3 precios de Hotel Mar. Otro se queda como estaba: ya tenía el suyo.")).toBeTruthy();
  });

  it("consulta el precio de un artículo a una cantidad y dice de dónde sale", async () => {
    render(<PreciosEspeciales dueno={{ clienteId: "c1" }} />);
    fireEvent.click(await screen.findByRole("button", { name: "Consultar un precio" }));
    const dialogo = within(screen.getByRole("dialog", { name: "Precio para Bar Pepe" }));
    fireEvent.change(dialogo.getByLabelText("Artículo"), { target: { value: "ace" } });
    fireEvent.mouseDown(await dialogo.findByRole("option", { name: /Aceite/ }));
    fireEvent.change(dialogo.getByLabelText("Cantidad (ud)"), { target: { value: "6" } });
    const sale = texto(await dialogo.findByRole("status"));
    expect(sale).toContain("8,55 € por ud, 9,41 € con IVA");
    expect(sale).toContain("Precio especial del cliente, por su familia, sobre la tarifa Mayorista. No se puede cambiar en el documento.");
  });

  it("sin permiso se ven, pero no se tocan", async () => {
    tienePermiso.mockReturnValue(false);
    render(<PreciosEspeciales dueno={{ clienteId: "c1" }} />);
    await screen.findByText("Conservas");
    ["+ Poner precio", "Cambiar", "Copiar de otro"].forEach((name) => expect(screen.queryByRole("button", { name })).toBeNull());
    expect(screen.getByRole("button", { name: "Consultar un precio" })).toBeTruthy();
  });

  it("los de un tipo no tienen consulta de precio: depende de cada cliente", async () => {
    render(<PreciosEspeciales dueno={{ tipoClienteId: "tc1" }} />);
    expect(await screen.findByText(/a los clientes de este tipo/)).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Consultar un precio" })).toBeNull();
  });
});

describe("precios especiales de un artículo", () => {
  const montar = (soloLectura = false) => render(<EspecialesArticulo productoId="p1" nombre="Aceite" unidad="ud" soloLectura={soloLectura} />);

  it("enseña quién lo tiene y a cuánto", async () => {
    montar(true);
    const pepe = texto((await screen.findByText("Bar Pepe")).closest("tr")!);
    expect(pepe).toContain("8,00 € por ud");
    expect(pepe).toContain("37,5 %");
    const horeca = texto(screen.getByText("Horeca").closest("tr")!);
    expect(horeca).toContain("Tipo de cliente");
    expect(horeca).toContain("Solo Frutas Levante");
    expect(horeca).toContain("Tarifa −3 %");
    expect(screen.queryByRole("button", { name: "+ Poner precio a un cliente" })).toBeNull();
  });

  it("los que lo tienen por su familia dicen de dónde sale y se les puede poner uno suyo", async () => {
    delArticulo = [deFamilia("c7", "Hotel Mar")];
    get.mockImplementation((ruta: string) => Promise.resolve(ruta === "/precios-especiales?clienteId=c7" ? { ...DEL_CLIENTE, nombre: "Hotel Mar" } : respuesta(ruta)));
    montar();
    const hotel = texto((await screen.findByText("Hotel Mar")).closest("tr")!);
    expect(hotel).toContain("Tarifa −5 %");
    expect(hotel).toContain("Por su familia, Conservas");
    fireEvent.click(screen.getByRole("button", { name: "Poner el precio de Hotel Mar" }));
    expect(await screen.findByRole("dialog", { name: "Aceite para Hotel Mar" })).toBeTruthy();
  });

  it("si son muchos, los que no son suyos se enseñan al pedirlos", async () => {
    delArticulo = [1, 2, 3, 4, 5].map((n) => deFamilia(`c${n + 10}`, `Bar ${n}`));
    montar();
    expect(await screen.findByText("Bar Pepe")).toBeTruthy();
    expect(screen.queryByText("Bar 1")).toBeNull();
    expect(screen.getByText(/Otros 5 tienen un precio por su familia/)).toBeTruthy();
    fireEvent.click(screen.getByRole("button", { name: "Verlos" }));
    expect(screen.getByText("Bar 1")).toBeTruthy();
  });

  it("lo cambia con las reglas de ese cliente y lo quita", async () => {
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "Editar el precio de Bar Pepe" }));
    let dialogo = within(await screen.findByRole("dialog", { name: "Aceite para Bar Pepe" }));
    await dialogo.findByText(/En su ficha/);
    fireEvent.change(dialogo.getByLabelText("Valor, precio 1"), { target: { value: "7,5" } });
    fireEvent.click(dialogo.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/precios-especiales/precios", expect.objectContaining({ clienteId: "c1", soloEmpresa: false, productoId: "p1", precios: [expect.objectContaining({ precio: 7.5 })] })));

    fireEvent.click(await screen.findByRole("button", { name: "Editar el precio de Bar Pepe" }));
    dialogo = within(await screen.findByRole("dialog", { name: "Aceite para Bar Pepe" }));
    fireEvent.click(dialogo.getByRole("button", { name: "Quitar el precio especial" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/tarifas/precios/l1"));
  });
});
