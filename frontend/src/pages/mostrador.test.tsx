// V4b1: el puesto de venta: buscar o leer artículos, cobrar de varias maneras, dar ticket o factura, dejar tickets a medias y volver a imprimir.
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";

const { get, post, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { sin: "" } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => p !== permisos.sin, token: "t", usuario: null, empresa: { id: "e1" } } }));

import { ApiError } from "../lib/api";
import { paginaDeRollo } from "../lib/imprimirRollo";
import { identificador } from "../lib/identificador";
import { billetesPara, cambioDe, errorDePago, faltaPorPagar, type ArticuloMostrador, type LineaPrevista, type Pago, type TicketPrevisto } from "../lib/mostrador";
import { redondear } from "../lib/redondeo";
import { ProveedorToast } from "../lib/toast";
import { Mostrador } from "./Mostrador";

const AGUA: ArticuloMostrador = { id: "p1", referencia: "A1", nombre: "Agua 1,5 l", unidad: "ud", precio: 0.66, hay: 20 };
const PAN: ArticuloMostrador = { id: "p2", referencia: "B2", nombre: "Pan de molde", unidad: "ud", precio: 2.2, hay: 0 };
const MIEL: ArticuloMostrador = { id: "p3", referencia: "C3", nombre: "Miel", unidad: "ud", precio: 10, hay: null };
const TODOS = [AGUA, PAN, MIEL];
const BAR = { id: "c1", codigo: "1", nombre: "Bar La Plaza SL", nifFiscal: "B12345674" };

type Cuerpo = { clienteId: string | null; completa: boolean; lineas: { productoId: string | null; descripcion: string | null; cantidad: number; precioConIva: number | null; porcentajeDescuento: number | null }[] };
let mas: Partial<TicketPrevisto>;
let deLinea: Partial<LineaPrevista>;
/** Como lo calcula el servidor. */
function prever(c: Cuerpo): TicketPrevisto {
  const lineas = c.lineas.map((l) => {
    const articulo = TODOS.find((a) => a.id === l.productoId);
    const precio = l.precioConIva ?? (c.clienteId ? redondear((articulo?.precio ?? 0) / 2) : articulo?.precio ?? 0);
    const descuento = l.porcentajeDescuento ?? 0;
    return {
      descripcion: articulo?.nombre ?? l.descripcion ?? "", cantidad: l.cantidad, unidad: "ud", precio, descuento, importe: redondear(l.cantidad * precio * (1 - descuento / 100)), codigoIva: "IVA10", porcentajeIva: 10,
      deDonde: c.clienteId && l.precioConIva === null ? "Precio especial del cliente" : null, precioFijo: false, hay: articulo?.hay ?? null, ...deLinea,
    };
  });
  const total = redondear(lineas.reduce((s, l) => s + l.importe, 0));
  return { lineas, base: redondear(total / 1.1), iva: redondear(total - total / 1.1), recargo: 0, total, impuestos: [], serie: "T", necesitaFactura: null, avisos: [], ...mas };
}

let datos: Record<string, unknown>;
let emitir: (cuerpo: Record<string, unknown>) => unknown;
beforeEach(() => {
  localStorage.clear();
  document.getElementById("rollo-impresion")?.remove();
  permisos.sin = "";
  mas = {};
  deLinea = {};
  [get, post, del, archivo].forEach((f) => f.mockReset());
  datos = {
    "/tickets/articulos": TODOS, "/tickets/aparcados": [], "/clientes/buscar": { elementos: [BAR] }, "/impuestos": [{ codigo: "IVA21", nombre: "IVA general", porcentaje: 21 }, { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10 }],
    "/tickets/opciones": { metodos: ["Efectivo", "Tarjeta", "Bizum"], cobrosMaximos: 10, maximoTicket: 3000 },
    "/familias/arbol": [{ id: "f1", nombre: "Bebidas", activo: true, hijos: [{ id: "f2", nombre: "Aguas", activo: true, hijos: [] }, { id: "f3", nombre: "Vieja", activo: false, hijos: [] }] }],
  };
  emitir = (c) => ({ id: c.id, numeroCompleto: c.completa ? "FA2026/000009" : "T2026/000012", tipo: c.completa ? "Ordinaria" : "Simplificada", total: c.totalPrevisto });
  get.mockImplementation((r: string) => {
    if (r.startsWith("/productos/por-codigo")) {
      const codigo = new URLSearchParams(r.split("?")[1]).get("codigo");
      const leido = codigo === "8410000000017" ? { producto: { id: "p1", nombre: AGUA.nombre }, unidad: "ud", factor: 1, cantidad: 1 } : codigo === "18410000000014" ? { producto: { id: "p1", nombre: AGUA.nombre }, unidad: "caja", factor: 6, cantidad: 6 } : null;
      return leido ? Promise.resolve(leido) : Promise.reject(new ApiError("No existe.", 404));
    }
    return Promise.resolve(datos[r.split("?")[0]] ?? []);
  });
  post.mockImplementation(async (r: string, c: never) => {
    if (r === "/tickets/prever") return prever(c);
    if (r === "/tickets") return emitir(c);
    if (r === "/tickets/aparcados") return { ...(c as object), id: "a9" };
    return (datos["/tickets/aparcados"] as { id: string }[]).find((t) => r === `/tickets/aparcados/${t.id}/recuperar`) ?? [];
  });
  del.mockResolvedValue(undefined);
  // El Blob de jsdom no sabe leerse como texto.
  archivo.mockResolvedValue({ text: () => Promise.resolve('<svg viewBox="0 0 204 300"></svg>') });
});

function montar(onSalir?: () => void) {
  const router = createMemoryRouter([{ path: "/tpv", element: <Mostrador onSalir={onSalir} /> }, { path: "*", element: <p>Otra pantalla</p> }], { initialEntries: ["/tpv"] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
/** El nombre de un botón entero, sin mirar si el espacio de delante del euro es de los que no se parten. */
const boton = (nombre: string) => new RegExp(`^${nombre.replace(/[.*+?()]/g, "\\$&").replace(/ /g, "\\s")}$`);
const pulsar = (nombre: string | RegExp, en: { getByRole: typeof screen.getByRole } = screen) => fireEvent.click(en.getByRole("button", { name: typeof nombre === "string" ? boton(nombre) : nombre }));
const mandados = (ruta: string) => post.mock.calls.filter((c) => c[0] === ruta).map((c) => c[1]);
const consultas = () => get.mock.calls.map((c) => c[0] as string).filter((r) => r.startsWith("/tickets/articulos"));
const buscador = () => screen.getByLabelText("Artículo o código de barras") as HTMLInputElement;
const papel = () => within(screen.getByRole("region", { name: "Ticket" }));
const lineas = () => within(screen.getByRole("list", { name: "Líneas del ticket" })).getAllByRole("listitem").map((l) => l.textContent!.replace(/\u00a0/g, " "));
const cobrarDe = (importe: string) => papel().findByRole("button", { name: new RegExp(`^Cobrar ${importe}`) });
async function anadir(nombre: RegExp) { fireEvent.click(await within(screen.getByRole("region", { name: "Artículos" })).findByRole("button", { name: nombre })); }
async function conCliente() {
  pulsar("Identificar cliente");
  fireEvent.change(document.getElementById("mostrador-cliente")!, { target: { value: "bar" } });
  fireEvent.mouseDown(await screen.findByRole("option", { name: /Bar La Plaza/ }));
}
async function leer(codigo: string) {
  fireEvent.change(buscador(), { target: { value: codigo } });
  fireEvent.keyDown(buscador(), { key: "Enter" });
}
async function abrirCobro(importe: string) {
  fireEvent.click(await cobrarDe(importe));
  return within(await screen.findByRole("dialog", { name: "Cobrar" }));
}

describe("Las cuentas del cobro", () => {
  const pago = (importe: string, entregado = "", metodo = "Efectivo"): Pago => ({ clave: importe + metodo, metodo, importe, entregado });

  it("propone los billetes que bastan, del más pequeño al más grande", () => {
    expect(billetesPara(12.45)).toEqual([15, 20, 50, 100, 200]);
    expect(billetesPara(3)).toEqual([5, 10, 20, 50, 100]);
    expect(billetesPara(20)).toEqual([50, 100, 200]);
    expect(billetesPara(0)).toEqual([]);
  });

  it("dice lo que falta, lo que sobra y el cambio, sin que baile un céntimo", () => {
    expect(faltaPorPagar(0.3, [pago("0.1"), pago("0.2")])).toBe(0);
    expect(cambioDe([pago("12.45", "20"), pago("30", "", "Tarjeta")])).toBe(7.55);
    expect(cambioDe([pago("12.45", "12.45")])).toBeNull();
    const cliente = { id: "c1", nombre: "Bar", nif: null };
    expect(errorDePago(10, [pago("10", "5")], false, null)).toBe("El importe entregado en efectivo no cubre el total.");
    expect(errorDePago(10, [pago("4")], false, cliente)).toBe("El importe cobrado no cubre el total.");
    expect(errorDePago(10, [pago("4")], true, null)).toBe("El importe cobrado no cubre el total.");
    expect(errorDePago(10, [pago("4")], true, cliente)).toBe("");
    expect(errorDePago(10, [pago("11")], false, cliente)).toBe("El importe cobrado supera el total.");
  });

  it("hace identificadores que el servidor entiende aunque se entre por http", () => {
    expect(identificador()).toMatch(/^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/);
    expect(identificador()).not.toBe(identificador());
  });
});

describe("Poner artículos", () => {
  it("al tocarlos suman, se cambian de una en una y el total lo dice el servidor", async () => {
    montar();
    expect(await screen.findByRole("button", { name: /Pan de molde/ })).toHaveTextContent("Agotado");
    expect(screen.getByRole("button", { name: /Agua/ })).toHaveTextContent("20 ud");
    await anadir(/Agua/);
    await anadir(/Agua/);
    await anadir(/Pan de molde/);
    await cobrarDe("3,52");
    expect(lineas()[0]).toMatch(/Agua 1,5 l0,66 €.*2.*1,32 €/);
    expect(lineas()[1]).toContain("Sin existencias");
    pulsar("Restar una unidad de Pan de molde");
    pulsar("Añadir una de Agua 1,5 l");
    await cobrarDe("1,98");
    expect(lineas()).toHaveLength(1);
    // Sin precio: el de su tarifa lo pone el servidor.
    expect(mandados("/tickets/prever").pop()).toEqual({ clienteId: null, completa: false, lineas: [{ productoId: "p1", descripcion: null, cantidad: 3, precioConIva: null, porcentajeDescuento: null, codigoIva: null }] });
    pulsar("Vaciar");
    expect(screen.getByText("Lee un código o selecciona un artículo.")).toBeInTheDocument();
    expect(papel().getByRole("button", { name: /^Cobrar/ })).toBeDisabled();
  });

  it("al leer un código añade lo que lleve, y el buscador queda listo para el siguiente en el acto", async () => {
    montar();
    await leer("8410000000017");
    expect(buscador().value).toBe("");
    await leer("18410000000014");
    await waitFor(() => expect(lineas()[0]).toContain("7"));
    await leer("4006381333931");
    expect(await screen.findByText("Sin artículos con el código 4006381333931.")).toBeInTheDocument();
    expect(buscador().value).toBe("4006381333931");
    expect(lineas()).toHaveLength(1);
  });

  it("por el nombre, Intro añade si solo sale uno", async () => {
    montar();
    await screen.findByRole("button", { name: /Miel/ });
    fireEvent.change(buscador(), { target: { value: "miel" } });
    datos["/tickets/articulos"] = [MIEL];
    await waitFor(() => expect(consultas().pop()).toBe("/tickets/articulos?texto=miel"));
    await waitFor(() => expect(screen.queryByRole("button", { name: /Pan de molde/ })).toBeNull());
    fireEvent.keyDown(buscador(), { key: "Enter" });
    await cobrarDe("10,00");
    expect(buscador().value).toBe("");
  });

  it("se elige por familias, y por las que cuelgan de ellas", async () => {
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "Bebidas" }));
    await waitFor(() => expect(consultas().pop()).toBe("/tickets/articulos?familiaId=f1"));
    const hijas = within(screen.getByRole("group", { name: "Subfamilias" }));
    expect(hijas.queryByText("Vieja")).toBeNull();
    pulsar("Aguas", hijas);
    await waitFor(() => expect(consultas().pop()).toBe("/tickets/articulos?familiaId=f2"));
    pulsar("Más vendidos");
    await waitFor(() => expect(consultas().pop()).toBe("/tickets/articulos"));
    expect(screen.queryByRole("group", { name: "Subfamilias" })).toBeNull();
  });

  it("al decir quién es el cliente, los precios son los suyos", async () => {
    montar();
    await anadir(/Miel/);
    await cobrarDe("10,00");
    await conCliente();
    await cobrarDe("5,00");
    expect(lineas()[0]).toContain("Precio especial del cliente");
    expect(consultas().pop()).toBe("/tickets/articulos?clienteId=c1");
    expect(papel().getByText("B12345674")).toBeInTheDocument();
    pulsar("Quitar");
    await cobrarDe("10,00");
  });
});

describe("Cambiar una línea", () => {
  it("el precio puesto a mano se dice, y se puede volver al de su tarifa", async () => {
    montar();
    await anadir(/Miel/);
    await cobrarDe("10,00");
    fireEvent.click(screen.getByTitle("Cambiar la línea"));
    let d = within(await screen.findByRole("dialog", { name: "Miel" }));
    expect(d.getByLabelText("Precio con IVA")).toHaveValue(10);
    fireEvent.change(d.getByLabelText("Cantidad"), { target: { value: "2" } });
    pulsar("Cambiar", d);
    await cobrarDe("20,00");
    // Solo se ha tocado la cantidad: el precio sigue siendo el de su tarifa.
    expect((mandados("/tickets/prever").pop() as Cuerpo).lineas[0].precioConIva).toBeNull();

    fireEvent.click(screen.getByTitle("Cambiar la línea"));
    d = within(await screen.findByRole("dialog", { name: "Miel" }));
    fireEvent.change(d.getByLabelText("Precio con IVA"), { target: { value: "9" } });
    fireEvent.change(d.getByLabelText("Descuento %"), { target: { value: "50" } });
    expect(d.getByText(/Resultado/)).toHaveTextContent("Resultado 9,00 € con el 50 % de descuento.");
    pulsar("Cambiar", d);
    await cobrarDe("9,00");
    expect(lineas()[0]).toContain("manual");

    fireEvent.click(screen.getByTitle("Cambiar la línea"));
    pulsar("Aplicar precio de tarifa", within(await screen.findByRole("dialog", { name: "Miel" })));
    await cobrarDe("20,00");
    fireEvent.click(screen.getByTitle("Cambiar la línea"));
    pulsar("Eliminar línea", within(await screen.findByRole("dialog", { name: "Miel" })));
    expect(screen.queryByTitle("Cambiar la línea")).toBeNull();
  });

  it("si su tarifa no deja, ni se cambia el precio ni le llega el descuento de todo el ticket", async () => {
    deLinea = { precioFijo: true };
    montar();
    await anadir(/Miel/);
    await cobrarDe("10,00");
    fireEvent.click(screen.getByTitle("Cambiar la línea"));
    const d = within(await screen.findByRole("dialog", { name: "Miel" }));
    expect(d.getByLabelText("Precio con IVA")).toBeDisabled();
    expect(d.getByText("La tarifa no permite cambiar el precio.")).toBeInTheDocument();
    pulsar("Cancelar", d);
    pulsar("Descuento");
    const todo = within(await screen.findByRole("dialog", { name: "Descuento en todo el ticket" }));
    expect(todo.getByRole("note")).toHaveTextContent("1 no compatible: no cambia.");
    fireEvent.change(todo.getByLabelText("Descuento %"), { target: { value: "10" } });
    pulsar("Aplicar", todo);
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect((mandados("/tickets/prever").pop() as Cuerpo).lineas[0].porcentajeDescuento).toBeNull();
  });

  it("un descuento en todo el ticket, y algo que no está en el catálogo", async () => {
    montar();
    await anadir(/Miel/);
    pulsar("Otro concepto");
    const d = within(await screen.findByRole("dialog", { name: "Otro concepto" }));
    pulsar("Añadir", d);
    expect(await d.findByRole("alert")).toHaveTextContent("Indica el concepto.");
    fireEvent.change(d.getByLabelText("Descripción"), { target: { value: "Arreglo" } });
    pulsar("Añadir", d);
    await waitFor(() => expect(d.getByRole("alert")).toHaveTextContent("Indica su precio."));
    fireEvent.change(d.getByLabelText("Precio con IVA"), { target: { value: "5.5" } });
    pulsar("Añadir", d);
    await cobrarDe("15,50");
    expect((mandados("/tickets/prever").pop() as Cuerpo).lineas[1]).toEqual({ productoId: null, descripcion: "Arreglo", cantidad: 1, precioConIva: 5.5, porcentajeDescuento: 0, codigoIva: "IVA21" });
    pulsar("Descuento");
    const todo = within(await screen.findByRole("dialog", { name: "Descuento en todo el ticket" }));
    fireEvent.change(todo.getByLabelText("Descuento %"), { target: { value: "10" } });
    pulsar("Aplicar", todo);
    await cobrarDe("13,95");
  });
});

describe("Cobrar", () => {
  it("en efectivo dice el cambio, imprime el ticket y deja el mostrador listo para el siguiente", async () => {
    montar();
    await anadir(/Miel/);
    const d = await abrirCobro("10,00");
    pulsar("20 €", d);
    expect(d.getByRole("status")).toHaveTextContent("Cambio 10,00 €");
    pulsar("Cobrar 10,00 €", d);
    expect(await papel().findByRole("status")).toHaveTextContent("T2026/000012 · 10,00 € · Efectivo");
    expect(papel().getByRole("status")).toHaveTextContent("Cambio 10,00 €");
    const [enviado] = mandados("/tickets") as Record<string, unknown>[];
    expect(enviado).toMatchObject({ clienteId: null, completa: false, totalPrevisto: 10, cobros: [{ metodo: "Efectivo", importe: 10, entregado: 20 }] });
    await waitFor(() => expect(archivo).toHaveBeenCalledWith(`/facturas/${enviado.id}/rollo.svg`));
    await waitFor(() => expect(document.getElementById("rollo-impresion")).toHaveAttribute("sandbox", "allow-same-origin allow-modals"));
    expect((document.getElementById("rollo-impresion") as HTMLIFrameElement).srcdoc).toContain('<svg viewBox="0 0 204 300">');
    // Imprimir se lleva el cursor a su marco: tiene que volver al buscador, que es donde lee el lector.
    const marco = document.getElementById("rollo-impresion") as HTMLIFrameElement;
    const imprime = vi.fn(() => marco.focus());
    Object.defineProperty(marco, "contentWindow", { value: { focus: () => marco.focus(), print: imprime } });
    buscador().focus();
    fireEvent.load(marco);
    await waitFor(() => expect(imprime).toHaveBeenCalled());
    expect(buscador()).toHaveFocus();
    // El siguiente lleva otro identificador y borra lo que se decía del anterior.
    await anadir(/Miel/);
    expect(papel().queryByRole("status")).toBeNull();
    fireEvent.submit((await abrirCobro("10,00")).getByRole("button", { name: /^Cobrar 10/ }).closest("form")!);
    await waitFor(() => expect(mandados("/tickets")).toHaveLength(2));
    expect((mandados("/tickets")[1] as { id: string }).id).not.toBe(enviado.id);
  });

  it("de varias maneras: lo que falta pasa a la siguiente", async () => {
    montar();
    await anadir(/Miel/);
    const d = await abrirCobro("10,00");
    pulsar("Tarjeta", d);
    expect(d.queryByLabelText("Entregado")).toBeNull();
    fireEvent.change(d.getByLabelText("Importe en tarjeta"), { target: { value: "6" } });
    expect(d.getByText(/Faltan 4,00 €/)).toHaveTextContent("Para dejar importe pendiente, identifica al cliente.");
    expect(d.getByRole("button", { name: /^Cobrar 10/ })).toBeDisabled();
    pulsar("Efectivo", d);
    expect(d.getByLabelText("Importe en efectivo")).toHaveValue(4);
    fireEvent.change(d.getByLabelText("Entregado"), { target: { value: "3" } });
    expect(d.getByRole("button", { name: /^Cobrar 10/ })).toBeDisabled();
    pulsar("Justo", d);
    pulsar("Cobrar 10,00 €", d);
    await waitFor(() => expect(mandados("/tickets")[0]).toMatchObject({ cobros: [{ metodo: "Tarjeta", importe: 6, entregado: null }, { metodo: "Efectivo", importe: 4, entregado: 4 }] }));
  });

  it("un cliente conocido puede dejar una parte a deber", async () => {
    montar();
    await anadir(/Miel/);
    await cobrarDe("10,00");
    await conCliente();
    const d = await abrirCobro("5,00");
    fireEvent.change(d.getByLabelText("Importe en efectivo"), { target: { value: "2" } });
    fireEvent.click(d.getByLabelText("Bar La Plaza SL queda pendiente 3,00 €"));
    pulsar("Cobrar 2,00 € y emitir ticket", d);
    expect(await papel().findByText("Pendiente de cobro 3,00 €")).toBeInTheDocument();
    expect(mandados("/tickets")[0]).toMatchObject({ clienteId: "c1", cobros: [{ metodo: "Efectivo", importe: 2 }] });
  });

  it("si no puede ir en un ticket dice por qué, y la factura pide el cliente", async () => {
    mas = { necesitaFactura: "Un ticket no puede pasar de 3.000,00 €." };
    montar();
    await anadir(/Miel/);
    const d = await abrirCobro("10,00");
    expect(d.getByText("Un ticket no puede pasar de 3.000,00 €.")).toBeInTheDocument();
    expect(d.getByRole("button", { name: /^Cobrar 10/ })).toBeDisabled();
    mas = {};
    pulsar("Crear factura", d);
    fireEvent.change(await d.findByLabelText("Cliente"), { target: { value: "bar" } });
    fireEvent.mouseDown(await d.findByRole("option", { name: /Bar La Plaza/ }));
    fireEvent.click(await d.findByRole("button", { name: boton("Cobrar 5,00 €") }));
    expect(await papel().findByRole("status")).toHaveTextContent("FA2026/000009");
    expect(mandados("/tickets")[0]).toMatchObject({ clienteId: "c1", completa: true, totalPrevisto: 5 });
  });

  it("si al cobrarlo ya no suma lo mismo, lo dice, enseña lo nuevo y no pierde el ticket", async () => {
    montar();
    await anadir(/Miel/);
    const d = await abrirCobro("10,00");
    emitir = () => { throw new ApiError("Sumaba 10,00 € y ahora sumaría 12,00 €.", 409, "ticket.total_distinto"); };
    deLinea = { importe: 12 };
    pulsar("Cobrar 10,00 €", d);
    expect(await d.findByRole("alert")).toHaveTextContent("ahora sumaría 12,00 €");
    emitir = (c) => ({ id: c.id, numeroCompleto: "T2026/000013", total: c.totalPrevisto });
    fireEvent.click(await d.findByRole("button", { name: boton("Cobrar 12,00 €") }));
    expect(await papel().findByRole("status")).toHaveTextContent("T2026/000013");
    // El mismo identificador: si el primero hubiera llegado a emitirse, no saldrían dos.
    const [primero, segundo] = mandados("/tickets") as { id: string }[];
    expect(segundo.id).toBe(primero.id);
  });

  it("quien no puede cobrar lo deja pendiente", async () => {
    permisos.sin = "cobro.registrar";
    montar();
    await anadir(/Miel/);
    const d = await abrirCobro("10,00");
    expect(d.queryByRole("group", { name: "Forma de pago" })).toBeNull();
    pulsar("Emitir ticket", d);
    expect(await papel().findByText("Pendiente de cobro 10,00 €")).toBeInTheDocument();
    expect(mandados("/tickets")[0]).toMatchObject({ cobros: null });
  });

  it("no imprime solo si se le dice que no, y se acuerda", async () => {
    montar();
    fireEvent.click(await screen.findByLabelText("Imprimir al cobrar"));
    await anadir(/Miel/);
    pulsar("Cobrar 10,00 €", await abrirCobro("10,00"));
    await papel().findByRole("status");
    expect(archivo).not.toHaveBeenCalled();
    pulsar("Imprimir", papel());
    await waitFor(() => expect(archivo).toHaveBeenCalledTimes(1));
    cleanup();
    montar();
    expect(await screen.findByLabelText("Imprimir al cobrar")).not.toBeChecked();
  });
});

describe("Los tickets a medias", () => {
  const MESA = { id: "a1", nombre: "Mesa 4", clienteId: null, clienteNombre: null, conFactura: false, total: 2.2, aparcadoEn: "2026-12-24T10:00:00Z", aparcadoPor: "Luis", lineas: [{ productoId: "p2", descripcion: "Pan de molde", cantidad: 1, precioConIva: null, descuento: null, codigoIva: null }] };

  it("el que se está haciendo se queda en este navegador aunque se cierre la pantalla", async () => {
    montar();
    await anadir(/Miel/);
    cleanup();
    montar();
    await cobrarDe("10,00");
    expect(lineas()[0]).toContain("Miel");
  });

  it("se deja a medias con un nombre, y al seguir con otro el que había no se pierde", async () => {
    datos["/tickets/aparcados"] = [MESA];
    montar();
    await anadir(/Miel/);
    await cobrarDe("10,00");
    fireEvent.keyDown(window, { key: "F8" });
    const nombre = within(await screen.findByRole("dialog", { name: "Aparcar ticket" }));
    fireEvent.change(nombre.getByLabelText("Nombre"), { target: { value: "Señora del perro" } });
    pulsar("Guardar", nombre);
    await waitFor(() => expect(papel().getByRole("button", { name: "En curso 2" })).toBeInTheDocument());
    expect(mandados("/tickets/aparcados")[0]).toEqual({ nombre: "Señora del perro", clienteId: null, conFactura: false, total: 10, lineas: [{ productoId: "p3", descripcion: "Miel", cantidad: 1, precioConIva: null, descuento: null, codigoIva: null }] });

    await anadir(/Agua/);
    await cobrarDe("0,66");
    pulsar("En curso 2");
    const lista = within(await screen.findByRole("dialog", { name: "Tickets aparcados" }));
    expect((await lista.findByText("Mesa 4")).closest("li")).toHaveTextContent("1 línea");
    pulsar("Seguir", lista);
    await cobrarDe("2,20");
    expect(lineas()).toHaveLength(1);
    expect((mandados("/tickets/aparcados")[1] as { lineas: { descripcion: string }[] }).lineas[0].descripcion).toBe("Agua 1,5 l");
  });

  it("si otro se ha adelantado, lo dice y no toca lo que hay", async () => {
    datos["/tickets/aparcados"] = [MESA];
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "En curso 1" }));
    const lista = within(await screen.findByRole("dialog", { name: "Tickets aparcados" }));
    post.mockRejectedValueOnce(new ApiError("Ese ticket ya no está a medias.", 404));
    fireEvent.click(await lista.findByRole("button", { name: "Seguir" }));
    expect(await screen.findByText("Ese ticket ya no está a medias.")).toBeInTheDocument();
    pulsar("Borrar Mesa 4", lista);
    expect(await lista.findByText("No hay tickets.")).toBeInTheDocument();
    expect(del).toHaveBeenCalledWith("/tickets/aparcados/a1");
  });
});

describe("Lo ya vendido", () => {
  it("se vuelve a imprimir, se manda o se abre", async () => {
    datos["/tickets/ultimos"] = [
      { id: "t1", numero: "T2026/000012", esFactura: false, fecha: "2020-01-02", hora: "10:05:33", cliente: "Bar La Plaza SL", total: 10, metodos: "Tarjeta y efectivo", pendiente: 3, anulada: false },
      { id: "t0", numero: "T2026/000011", esFactura: false, fecha: "2020-01-02", hora: null, cliente: null, total: 4, metodos: null, pendiente: 0, anulada: true },
    ];
    datos["/facturas/t1/destinatarios"] = [];
    const router = montar();
    fireEvent.click(await screen.findByRole("button", { name: "Últimas ventas" }));
    const d = within(await screen.findByRole("dialog", { name: "Últimas ventas" }));
    const primera = (await d.findByText("T2026/000012")).closest("li")!;
    expect(primera).toHaveTextContent("02/01/2020 · 10:05 · Bar La Plaza SL · Tarjeta y efectivo · debe 3,00 €");
    expect(d.getByText("Anulado")).toBeInTheDocument();
    pulsar("Imprimir", within(primera));
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/facturas/t1/rollo.svg"));
    pulsar("Enviar", within(primera));
    expect(await screen.findByRole("dialog", { name: "Enviar el ticket T2026/000012" })).toBeInTheDocument();
    pulsar("Cancelar");
    fireEvent.click(await screen.findByRole("button", { name: "T2026/000012" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/facturas/t1"));
  });

  it("enseña lo cobrado hoy por cómo se ha pagado", async () => {
    datos["/informes/cierre-caja"] = { totalCobrado: 42.45, totalPagado: 5, neto: 37.45, cobrosPorMetodo: [{ metodo: "Tarjeta", importe: 30, numero: 1 }, { metodo: "Efectivo", importe: 12.45, numero: 2 }] };
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "Cobrado hoy" }));
    const d = within(await screen.findByRole("dialog", { name: /Cobrado hoy/ }));
    expect((await d.findByText("Efectivo")).closest("tr")).toHaveTextContent("2 cobros12,45 €");
    expect(d.getByText("Cobrado").closest("tr")).toHaveTextContent("42,45 €");
  });
});

describe("El teclado", () => {
  it("F2 cobra y F4 busca al cliente, solo si es la pantalla que se ve", async () => {
    const salir = vi.fn();
    montar(salir);
    await anadir(/Miel/);
    await cobrarDe("10,00");
    const marco = document.querySelector(".mostrador")!.parentElement!;
    marco.hidden = true;
    fireEvent.keyDown(window, { key: "F2" });
    expect(screen.queryByRole("dialog", { hidden: true })).toBeNull();
    marco.hidden = false;
    fireEvent.keyDown(window, { key: "F4" });
    expect(document.getElementById("mostrador-cliente")).toHaveFocus();
    fireEvent.keyDown(window, { key: "F2" });
    expect(await screen.findByRole("dialog", { name: "Cobrar" })).toBeInTheDocument();
    fireEvent.keyDown(window, { key: "Escape" });
    expect(screen.queryByRole("dialog")).toBeNull();
    pulsar("Salir");
    expect(salir).toHaveBeenCalled();
  });
});

it("el papel va a 72 mm, con la letra de la aplicación y sin ejecutar nada", () => {
  const pagina = paginaDeRollo('<?xml version="1.0" encoding="utf-8" ?>\n<svg viewBox="0 0 204 300"></svg>');
  expect(pagina).toContain("@page{size:72mm auto;margin:0}");
  expect(pagina).toContain('href="/fuentes.css"');
  expect(pagina).not.toContain("<?xml");
});
