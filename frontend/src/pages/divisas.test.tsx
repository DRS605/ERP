import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), permisos: { puede: true } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => permisos.puede } }));

import { mensajeTraidos } from "../lib/divisas";
import { Divisas } from "./Divisas";

const cambio = (id: string, fecha: string, porEuro: number, origen = "Manual") => ({ id, divisa: "USD", fecha, tasaEur: 1 / porEuro, porEuro, origen });
const LISTA = [
  { codigo: "USD", nombre: "Dólar estadounidense", decimales: 2, ultimo: cambio("2", "2026-12-02", 1.085, "BancoCentralEuropeo"), cambios: 2 },
  { codigo: "GBP", nombre: "Libra esterlina", decimales: 2, ultimo: null, cambios: 0 },
];

const montar = () => render(<ProveedorToast><Divisas /></ProveedorToast>);

describe("Divisas y sus tipos de cambio", () => {
  beforeEach(() => {
    vi.clearAllMocks();
    permisos.puede = true;
    get.mockImplementation((ruta: string) => Promise.resolve(ruta === "/divisas/cambios" ? LISTA : [cambio("2", "2026-12-02", 1.085, "BancoCentralEuropeo"), cambio("1", "2026-12-01", 1.08)]));
    post.mockResolvedValue({});
    del.mockResolvedValue(undefined);
  });

  it("dice el último cambio de cada una, por un euro y por una unidad, y de dónde sale", async () => {
    montar();
    const fila = (await screen.findByText("Dólar estadounidense")).closest("tr")!;
    expect(within(fila).getByText("1,0850")).toBeInTheDocument();
    expect(within(fila).getByText("0,921659")).toBeInTheDocument();
    expect(within(fila).getByText("02/12/2026")).toBeInTheDocument();
    expect(within(fila).getByText("Banco Central Europeo")).toBeInTheDocument();
  });

  it("al escribir el cambio de una manera sale la otra, y se manda el que se ha escrito", async () => {
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "+ Nuevo tipo de cambio" }));
    fireEvent.change(screen.getByLabelText("USD por 1 €"), { target: { value: "1.25" } });
    expect(screen.getByLabelText("Euros por 1 USD")).toHaveValue(0.8);
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/tipos-cambio", expect.objectContaining({ divisa: "USD", porEuro: 1.25 })));
    expect(post.mock.calls[0][1]).not.toHaveProperty("tasaEur");

    fireEvent.click(await screen.findByRole("button", { name: "+ Nuevo tipo de cambio" }));
    fireEvent.change(screen.getByLabelText("Divisa"), { target: { value: "GBP" } });
    fireEvent.change(screen.getByLabelText("Euros por 1 GBP"), { target: { value: "1.16" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/tipos-cambio", expect.objectContaining({ divisa: "GBP", tasaEur: 1.16 })));
  });

  it("sin cambio no se guarda", async () => {
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "+ Nuevo tipo de cambio" }));
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    expect(await screen.findByText("Escribe el tipo de cambio.")).toBeInTheDocument();
    expect(post).not.toHaveBeenCalled();
  });

  it("trae los del Banco Central Europeo", async () => {
    post.mockResolvedValue({ fecha: "2026-12-22", divisas: 30, nuevos: 1860, aPropios: 1 });
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "Traer del Banco Central Europeo" }));
    expect(await screen.findByText("Traídos 1860 tipos de cambio. El último es del 22/12/2026. Hay uno puesto a mano que no se ha tocado.")).toBeInTheDocument();
    expect(post).toHaveBeenCalledWith("/tipos-cambio/bce");
  });

  it("la ficha enseña todos los de la divisa y deja quitar uno", async () => {
    montar();
    fireEvent.click(await screen.findByText("Dólar estadounidense"));
    expect(await screen.findByText("01/12/2026")).toBeInTheDocument();
    fireEvent.click(screen.getAllByRole("button", { name: "Quitar" })[1]);
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Quitar" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/tipos-cambio/1"));
  });

  it("quien no lleva los ajustes solo los mira", async () => {
    permisos.puede = false;
    montar();
    expect(await screen.findByText("Dólar estadounidense")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Nuevo tipo|Banco Central/ })).toBeNull();
  });

  it("si ya se estaba al día, lo dice", () => {
    expect(mensajeTraidos({ fecha: "2026-12-22", divisas: 30, nuevos: 0, aPropios: 0 })).toBe("Ya estabas al día: el último es del 22/12/2026.");
  });
});
