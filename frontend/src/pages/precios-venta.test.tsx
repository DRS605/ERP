import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import { consultaVenta, deDondeSale, deLaRuta, filtrosVentaIniciales, situacionesVenta, type ListaPrecios, type PrecioLista, type TramoVenta } from "../lib/listaPrecios";

const { get, post, archivo } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true } }));

import { PreciosVenta } from "./PreciosVenta";

// A6c2: lista de precios de venta de una tarifa, de un cliente o de un tipo de cliente.

const tramo = (t: Partial<TramoVenta>): TramoVenta => ({ cantidadDesde: 0, precio: 10, descuento: 0, neto: 10, hasta: null, origen: "Catalogo", tarifa: null, ambito: null, sobre: null, ...t });
const precio = (p: Partial<PrecioLista> & Pick<PrecioLista, "productoId" | "articulo">): PrecioLista => ({
  referencia: null, variantes: 0, codigoBarras: null, familia: null, porcentajeIva: 21, unidad: "ud", precioPor: 1, tramos: [tramo({})], hasta: null, anterior: null, variacion: null, faltaCambio: null, ...p,
});
const FOLIOS = precio({
  productoId: "a1", articulo: "Folios", referencia: "FOL", unidad: "caja", hasta: "2026-12-31", anterior: 25, variacion: -4,
  tramos: [tramo({ precio: 24, neto: 24, origen: "Tarifa", tarifa: "Mayorista", ambito: "Articulo", hasta: "2026-12-31" }), tramo({ cantidadDesde: 10, precio: 24, descuento: 10, neto: 21.6, origen: "Tarifa", tarifa: "Mayorista", ambito: "Articulo" })],
});
const CAMISETA = precio({ productoId: "a2", articulo: "Camiseta", referencia: "CAM", variantes: 6 });
const DATOS: ListaPrecios = {
  dia: "2026-12-22", de: "Tarifa", deId: "t1", nombre: "Mayorista", divisa: "EUR", conIva: false, valeHasta: null, comparar: null, agrupacion: "Familia", filtros: [],
  grupos: [{ clave: "f1", nombre: "Papelería", precios: [FOLIOS] }, { clave: "", nombre: "Sin familia", precios: [CAMISETA, precio({ productoId: "a3", articulo: "A medida", tramos: [] })] }],
  resumen: { precios: 3, propios: 1, deFicha: 1, ofertas: 1, sinPrecio: 1, suben: 0, bajan: 1 },
};
let datos = DATOS;

function Donde() {
  const l = useLocation();
  return <span data-testid="ruta">{l.pathname + l.search}</span>;
}
const abrir = (ruta = "/precios-venta?tarifa=t1") =>
  render(<MemoryRouter initialEntries={[ruta]}><Donde /><Routes><Route path="/precios-venta" element={<PreciosVenta />} /><Route path="*" element={null} /></Routes></MemoryRouter>);
const texto = (e: HTMLElement) => (e.textContent ?? "").replace(/\s/g, " ");
const ultima = () => get.mock.calls.map((c) => c[0] as string).filter((r) => r.startsWith("/informes/precios-venta")).pop()!;

beforeEach(() => {
  vi.clearAllMocks();
  datos = DATOS;
  get.mockImplementation((ruta: string) => Promise.resolve(
    ruta.startsWith("/informes/precios-venta") ? datos
      : ruta.startsWith("/tarifas") ? [{ id: "t1", nombre: "Mayorista" }, { id: "t2", nombre: "Venta al público" }]
        : ruta.startsWith("/tipos-tercero") ? [{ id: "ti1", nombre: "Horeca" }]
          : ruta.startsWith("/clientes/buscar") ? { elementos: [{ id: "c1", codigo: "7", nombre: "Bar Pepe" }] }
            : ruta.startsWith("/clientes/c1/destinatarios") ? [{ email: "compras@pepe.es" }, { email: "bar@pepe.es" }] : []));
});

describe("utilidades", () => {
  it("la consulta lleva solo lo elegido y, para el impreso, qué se enseña", () => {
    const f = { ...filtrosVentaIniciales("Cliente", "c1"), dia: "2026-01-31", comparar: "2026-01-01", iva: "sin" as const, texto: " fol ", situacion: "Suben" as const, variantes: true };
    expect(consultaVenta(f)).toBe("?cliente=c1&dia=2026-01-31&comparar=2026-01-01&conIva=false&texto=fol&situacion=Suben&variantes=true&agrupar=Familia&orden=Articulo");
    expect(consultaVenta(filtrosVentaIniciales(), { codigoBarras: true, soloNeto: false })).toBe("?agrupar=Familia&orden=Articulo&codigoBarras=true");
    expect(deLaRuta(new URLSearchParams("tipoCliente=ti1"))).toEqual({ de: "TipoCliente", id: "ti1" });
  });

  it("dice de dónde sale cada precio y por qué se puede filtrar", () => {
    expect(deDondeSale({ tramos: [tramo({}), tramo({ origen: "Cliente", ambito: "Familia", sobre: "Mayorista" })] })).toBe("Precio de la ficha del artículo; Precio especial del cliente, por su familia, sobre la tarifa Mayorista");
    expect(situacionesVenta("Cliente", true).map((s) => s.nombre)).toEqual(["Todos", "Precios especiales", "Al precio de su ficha", "Ofertas", "Suben", "Bajan", "Sin precio"]);
    expect(situacionesVenta("Ficha", false).map((s) => s.valor)).toEqual(["Todas", "DeFicha", "Ofertas", "SinPrecio"]);
  });
});

describe("pantalla", () => {
  it("enseña los precios por familia, con sus cantidades y de dónde salen", async () => {
    abrir();
    const tabla = await screen.findByRole("table", { name: "Precios de venta" });
    expect(ultima()).toBe("/informes/precios-venta?tarifa=t1&agrupar=Familia&orden=Articulo");
    const folios = texto(within(tabla).getByText("Folios").closest("tr")!);
    expect(folios).toContain("Menos de 10 cajas24,00 €10 cajas o más24,00 €por caja");
    expect(folios).toContain("−10 %21,60 €");
    expect(folios).toContain("31/12/2026Tarifa Mayorista");
    expect(texto(within(tabla).getByText("Camiseta").closest("tr")!)).toContain("6 variantes");
    expect(texto(within(tabla).getByText("A medida").closest("tr")!)).toContain("Sin precio");
    fireEvent.click(screen.getByRole("button", { name: "Abrir los precios de Folios" }));
    expect(screen.getByTestId("ruta").textContent).toBe("/productos/a1?pestana=precios");
  });

  it("compara con otro día y filtra por lo que ha cambiado", async () => {
    abrir();
    await screen.findByRole("table", { name: "Precios de venta" });
    expect(screen.queryByRole("button", { name: /^Bajan/ })).toBeNull();
    datos = { ...DATOS, comparar: "2026-12-01" };
    fireEvent.change(screen.getByLabelText("Comparar con el día"), { target: { value: "2026-12-01" } });
    expect(texto((await screen.findByText("−4 %")).closest("td")!)).toBe("−4 %antes 25,00 €");
    fireEvent.click(screen.getByRole("button", { name: /^Bajan/ }));
    await waitFor(() => expect(ultima()).toContain("comparar=2026-12-01&situacion=Bajan"));
    // Sin día con el que comparar no hay bajadas que filtrar.
    fireEvent.change(screen.getByLabelText("Comparar con el día"), { target: { value: "" } });
    await waitFor(() => expect(ultima()).toBe("/informes/precios-venta?tarifa=t1&agrupar=Familia&orden=Articulo"));
  });

  it("para un cliente hay que elegirlo, y su lista se le manda a su correo", async () => {
    abrir("/precios-venta");
    await screen.findByRole("table", { name: "Precios de venta" });
    get.mockClear();
    fireEvent.change(screen.getByLabelText("Precios de"), { target: { value: "Cliente" } });
    expect(await screen.findByText("Elige el cliente.")).toBeInTheDocument();
    datos = { ...DATOS, de: "Cliente", deId: "c1", nombre: "Bar Pepe" };
    fireEvent.change(screen.getByLabelText("Cliente"), { target: { value: "pepe" } });
    fireEvent.mouseDown(await screen.findByText("Bar Pepe"));
    fireEvent.click(screen.queryByText("Bar Pepe") ?? document.body);
    await screen.findByRole("table", { name: "Precios de venta" });
    expect(screen.getByTestId("ruta").textContent).toBe("/precios-venta?cliente=c1");
    expect(screen.getByLabelText("Cliente")).toHaveTextContent("Bar Pepe");

    fireEvent.click(screen.getByLabelText("Imprimir solo el precio final"));
    fireEvent.click(screen.getByRole("button", { name: "Enviar por correo" }));
    const dialogo = await screen.findByRole("dialog", { name: "Enviar la lista de precios" });
    expect(within(dialogo).getByLabelText("Para")).toHaveValue("compras@pepe.es");
    fireEvent.change(within(dialogo).getByLabelText("Para"), { target: { value: "pepe" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Enviar" }));
    expect(await within(dialogo).findByRole("alert")).toHaveTextContent("Escribe el email de quien lo recibe.");
    fireEvent.change(within(dialogo).getByLabelText("Para"), { target: { value: "bar@pepe.es" } });
    post.mockResolvedValue(undefined);
    fireEvent.click(within(dialogo).getByRole("button", { name: "Enviar" }));
    expect(await screen.findByText("Enviada a bar@pepe.es.")).toBeInTheDocument();
    expect(post).toHaveBeenCalledWith("/informes/precios-venta/correo?cliente=c1&agrupar=Familia&orden=Articulo&soloNeto=true",
      { email: "bar@pepe.es", asunto: "Tarifa de precios", cuerpo: "Te enviamos nuestra tarifa de precios del 22/12/2026." });
  });

  it("si la tarifa no vale ese día, lo dice y no deja imprimir", async () => {
    get.mockImplementation((ruta: string) => (ruta.startsWith("/informes/precios-venta") ? Promise.reject(new Error("La tarifa «Mayorista» no vale el 22/12/2026: empieza el 01/01/2027.")) : Promise.resolve([])));
    abrir();
    expect(await screen.findByRole("alert")).toHaveTextContent("empieza el 01/01/2027");
    expect(screen.getByRole("button", { name: "Imprimir" })).toBeDisabled();
  });
});
