import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import { cambiosDeLaRuta, consultaCambios, cuandoCambio, diasAntes, filtrosCambiosIniciales, type CambioLista, type CambiosDePrecio } from "../lib/cambiosPrecio";

const { get, permisos } = vi.hoisted(() => ({ get: vi.fn(), permisos: { faltan: [] as string[] } }));
vi.mock("../lib/cliente", () => ({ api: { get, archivo: vi.fn() } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => !permisos.faltan.includes(p) } }));

import { CambiosPrecio } from "./CambiosPrecio";

// A6c2: qué precios de venta han cambiado entre dos días, en todas las tarifas.

const precio = (p: number | null, descuento = 0, unidad = "caja") => ({ precio: p, variacion: 0, descuento, unidad, precioPor: 1 });
type Cambio = CambioLista["cambio"];
const cambio = (c: Partial<Omit<CambioLista, "cambio">>, d: Partial<Cambio>): CambioLista => ({
  de: "Tarifa", deId: "t1", deNombre: "Tarifa Mayorista", divisa: "EUR", conIva: false, familia: null, situacion: "Suben", ...c,
  cambio: {
    registradoEn: "2026-12-22T09:05:00Z", usuario: "Ana", proceso: "Manual", detalle: null, ambito: "Articulo", nombre: "Folios", codigo: "FOL", desde: null, hasta: null, cantidadDesde: 0,
    anterior: null, nuevo: null, variacion: null, productoId: "a1", familiaId: null, sustituye: false, ...d,
  },
});
const DATOS: CambiosDePrecio = {
  desde: "2026-11-22", hasta: "2026-12-22", deNombre: null, articulo: null, agrupacion: "Dia", filtros: [], total: 3, usuarios: ["Ana", "Luis"],
  grupos: [{
    clave: "2026-12-22", nombre: "22/12/2026", cambios: [
      cambio({}, { anterior: precio(24), nuevo: precio(25.95), variacion: 8.13, desde: "2027-01-01", cantidadDesde: 10, proceso: "Modificacion", detalle: "+8 %" }),
      cambio({ de: "Cliente", deId: "c1", deNombre: "Bar Pepe", situacion: "Nuevos" }, { ambito: "Familia", productoId: null, familiaId: "f1", nombre: "Papelería", codigo: null, nuevo: precio(null, 10), hasta: "2026-12-31" }),
      cambio({ de: "Ficha", deId: null, deNombre: "Ficha del artículo", situacion: "Bajan" }, { anterior: precio(3, 0, "ud"), nuevo: precio(2.5, 0, "ud"), variacion: -16.67, usuario: null }),
    ],
  }],
  resumen: { cambios: 3, suben: 1, bajan: 1, nuevos: 1, quitados: 0, otros: 0 },
};
let datos = DATOS;

function Donde() {
  const l = useLocation();
  return <span data-testid="ruta">{l.pathname + l.search}</span>;
}
const abrir = (ruta = "/cambios-precio") =>
  render(<MemoryRouter initialEntries={[ruta]}><Donde /><Routes><Route path="/cambios-precio" element={<CambiosPrecio />} /><Route path="*" element={null} /></Routes></MemoryRouter>);
const texto = (e: HTMLElement) => (e.textContent ?? "").replace(/\s/g, " ");
const pedidas = () => get.mock.calls.map((c) => c[0] as string).filter((r) => r.startsWith("/informes/cambios-precio"));
const ultima = () => new URLSearchParams(pedidas().pop()!.split("?")[1]);

beforeEach(() => {
  vi.clearAllMocks();
  permisos.faltan = [];
  datos = DATOS;
  get.mockImplementation((ruta: string) => Promise.resolve(
    ruta.startsWith("/informes/cambios-precio") ? datos
      : ruta.startsWith("/tarifas") ? [{ id: "t1", nombre: "Mayorista" }]
        : ruta.startsWith("/clientes/buscar") ? { elementos: [{ id: "c1", codigo: "7", nombre: "Bar Pepe" }] } : []));
});

describe("utilidades", () => {
  it("de todos se ven los últimos 30 días; de uno, el último año", () => {
    expect(diasAntes("2026-03-01", 1)).toBe("2026-02-28");
    expect(filtrosCambiosIniciales({}, "2026-12-22").desde).toBe("2026-11-22");
    expect(filtrosCambiosIniciales({ articulo: "a1" }, "2026-12-22").desde).toBe("2025-12-22");
    expect(cambiosDeLaRuta(new URLSearchParams("cliente=c1"))).toEqual({ de: "Cliente", id: "c1", articulo: "" });
    expect(cambiosDeLaRuta(new URLSearchParams("articulo=a1"))).toEqual({ de: "", id: "", articulo: "a1" });
  });

  it("la hora es la de la península, esté donde esté el navegador", () => {
    expect(cuandoCambio("2026-07-22T22:30:00Z")).toBe("23/07/2026 00:30");
    expect(cuandoCambio("2026-12-31T22:59:00+00:00")).toBe("31/12/2026 23:59");
  });

  it("la consulta lleva solo lo elegido", () => {
    const f = { ...filtrosCambiosIniciales({ de: "Tarifa", id: "t1" }, "2026-12-22"), texto: " fol ", proceso: "Importacion" as const, situacion: "Bajan" as const };
    expect(consultaCambios(f, 500)).toBe("?desde=2025-12-22&hasta=2026-12-22&de=Tarifa&id=t1&texto=fol&proceso=Importacion&situacion=Bajan&agrupar=Dia&limite=500");
  });
});

describe("pantalla", () => {
  it("dice qué ha cambiado, cómo era, cómo queda, quién y cómo", async () => {
    abrir();
    const tabla = await screen.findByRole("table", { name: "Cambios de precio" });
    expect(ultima().get("de")).toBeNull();
    const filas = within(tabla).getAllByRole("row").slice(2).map(texto);
    expect(filas[0]).toBe("10:05AnaFoliosFOLTarifa MayoristaDesde 01/01/2027A partir de 1024,00 € por caja25,95 € por caja+8,1 %Modificación de precios+8 %");
    expect(filas[1]).toBe("10:05AnaPapeleríaToda la familiaBar PepeHasta 31/12/2026No lo habíaTarifa −10 %A mano");
    expect(filas[2]).toBe("10:05FoliosFOLFicha del artículoSiempre3,00 € por ud2,50 € por ud−16,7 %En su ficha");
    fireEvent.click(within(tabla).getByRole("button", { name: "Bar Pepe" }));
    expect(screen.getByTestId("ruta").textContent).toBe("/clientes/c1?pestana=precios");
  });

  it("filtra por de qué es, quién lo cambió y qué ha pasado", async () => {
    abrir();
    await screen.findByRole("table", { name: "Cambios de precio" });
    fireEvent.change(screen.getByLabelText("Precios de"), { target: { value: "Tarifa" } });
    fireEvent.change(screen.getByLabelText("Tarifa"), { target: { value: "t1" } });
    fireEvent.change(screen.getByLabelText("Quién"), { target: { value: "Luis" } });
    fireEvent.click(screen.getByRole("button", { name: /^Suben/ }));
    await waitFor(() => expect(Object.fromEntries(ultima())).toMatchObject({ de: "Tarifa", id: "t1", usuario: "Luis", situacion: "Suben", limite: "500" }));
    fireEvent.click(screen.getByRole("button", { name: "Quitar filtros" }));
    await waitFor(() => expect(ultima().get("de")).toBeNull());
    expect(ultima().get("usuario")).toBeNull();
  });

  it("desde un artículo se ve su último año, y se puede quitar para verlos todos", async () => {
    datos = { ...DATOS, articulo: "Folios" };
    abrir("/cambios-precio?articulo=a1");
    const tabla = await screen.findByRole("table", { name: "Cambios de precio" });
    expect(ultima().get("articulo")).toBe("a1");
    expect(within(tabla).queryByRole("columnheader", { name: "Artículo" })).toBeNull();
    datos = DATOS;
    fireEvent.click(screen.getByRole("button", { name: "Folios. Quitar el artículo" }));
    await waitFor(() => expect(ultima().get("articulo")).toBeNull());
    expect(screen.getByTestId("ruta").textContent).toBe("/cambios-precio");
  });

  it("si hay muchos enseña una parte y deja ver más", async () => {
    datos = { ...DATOS, total: 1234 };
    abrir();
    const pie = (await screen.findByRole("button", { name: "Ver más" })).closest("p")!;
    expect(texto(pie)).toBe("Se ven 3 de 1234 cambios. Ver más");
    fireEvent.click(screen.getByRole("button", { name: "Ver más" }));
    await waitFor(() => expect(ultima().get("limite")).toBe("1000"));
  });

  it("sin permiso para ver clientes no se ofrecen sus precios", async () => {
    permisos.faltan = ["cliente.leer"];
    abrir();
    await screen.findByRole("table", { name: "Cambios de precio" });
    expect(within(screen.getByLabelText("Precios de")).getAllByRole("option").map((o) => o.textContent)).toEqual(["Todos", "Las tarifas", "La ficha del artículo"]);
  });
});
