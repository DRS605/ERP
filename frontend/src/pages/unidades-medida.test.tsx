import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { UNIDADES } from "../lib/unidades.fixture";

const { get, post, put, del, permiso } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), permiso: { gestionar: true } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", async (original) => {
  const real = await original<typeof import("../lib/sesion")>();
  return { ...real, sesion: { ...real.sesion, tienePermiso: () => permiso.gestionar } };
});

import { UnidadesMedida } from "./UnidadesMedida";

const USO = {
  total: 2,
  articulos: [
    { id: "a1", codigo: "AGUA", nombre: "Agua 1,5 l", esBase: false, esCompra: true, esVenta: false, factor: 6, unidadBase: "botella" },
    { id: "a2", codigo: "BOLSA", nombre: "Bolsa", esBase: true, esCompra: false, esVenta: false, factor: 1, unidadBase: "bto" },
  ],
};

beforeEach(() => {
  permiso.gestionar = true;
  for (const f of [get, post, put, del]) f.mockReset();
  get.mockImplementation((ruta: string) => {
    if (ruta.split("?")[0] === "/unidades-medida") return Promise.resolve(UNIDADES);
    if (ruta.endsWith("/uso")) return Promise.resolve(ruta.includes("/u6/") ? USO : { total: 0, articulos: [] });
    return Promise.resolve(UNIDADES.find((u) => ruta === `/unidades-medida/${u.id}`) ?? []);
  });
  post.mockImplementation((_: string, cuerpo: Record<string, unknown>) => Promise.resolve({ ...UNIDADES[5], ...cuerpo, id: "u9" }));
  put.mockImplementation((_: string, cuerpo: Record<string, unknown>) => Promise.resolve({ ...UNIDADES[5], ...cuerpo }));
  del.mockResolvedValue(null);
});

const montar = () => render(<ProveedorToast><UnidadesMedida /></ProveedorToast>);
const poner = (id: string, value: string) => fireEvent.change(document.getElementById(id)!, { target: { value } });
const pulsar = (name: string | RegExp) => fireEvent.click(screen.getByRole("button", { name }));
async function abrir(nombre: string) {
  montar();
  fireEvent.click(await screen.findByText(nombre));
  await screen.findByRole("tab", { name: "Datos" });
}

describe("Unidades de medida", () => {
  it("lista las de alta, con su origen y su equivalencia, y busca por las otras formas de escribirla", async () => {
    montar();
    expect(await screen.findByText("Palé")).toBeInTheDocument();
    expect(within(screen.getByText("Unidad", { selector: "td, td *" }).closest("tr")!).getByText("De los artículos nuevos")).toBeInTheDocument();
    expect(screen.getByText(/1\.?000 kg/)).toBeInTheDocument();
    expect(screen.queryByText("Saco")).toBeNull();
    pulsar(/Incluir las de baja/);
    expect(screen.getByText("Saco")).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Buscar unidades"), { target: { value: "pallet" } });
    expect(screen.getByText("Palé")).toBeInTheDocument();
    expect(screen.queryByText("Caja")).toBeNull();
  });

  it("da de alta una unidad propia", async () => {
    montar();
    await screen.findByText("Palé");
    pulsar("+ Nueva unidad");
    poner("um_codigo", "big bag");
    poner("um_nombre", "Big bag");
    poner("um_edi", "x43");
    pulsar("Guardar");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/unidades-medida", expect.objectContaining({ codigo: "big bag", nombre: "Big bag", codigoEdi: "X43", magnitud: "Envase", equivalencia: null })));
    expect(await screen.findByText("Unidad «big bag» dada de alta.")).toBeInTheDocument();
  });

  it("al cambiar el código avisa de los artículos que lo cambian, y enseña cuáles son", async () => {
    await abrir("Bulto");
    fireEvent.click(await screen.findByRole("tab", { name: "Artículos (2)" }));
    const tabla = await screen.findByRole("table", { name: "Artículos que usan la unidad" });
    expect(within(tabla).getByText("6 botellas")).toBeInTheDocument();
    expect(within(tabla).getByText("Base")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("tab", { name: "Datos" }));
    poner("um_codigo", "bulto");
    expect(screen.getByRole("note")).toHaveTextContent("2 artículos con «bto» pasan a «bulto»");
    pulsar("Guardar");
    await waitFor(() => expect(put).toHaveBeenCalledWith("/unidades-medida/u6", expect.objectContaining({ codigo: "bulto" })));
  });

  it("una propia se unifica con otra; en uso, no se elimina", async () => {
    await abrir("Bulto");
    await screen.findByRole("tab", { name: "Artículos (2)" });
    pulsar("Eliminar");
    expect(await screen.findByText(/Unifícala con otra o dala de baja/)).toBeInTheDocument();
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button"));
    pulsar("Unificar con otra");
    await waitFor(() => expect(within(document.getElementById("um_destino")!).getByRole("option", { name: "ud · Unidad" })).toBeInTheDocument());
    poner("um_destino", "u1");
    pulsar("Unificar");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/unidades-medida/u6/unificar/u1", {}));
    expect(del).not.toHaveBeenCalled();
  });

  it("las de la lista estándar no se eliminan ni se unifican, y sin permiso no se edita nada", async () => {
    await abrir("Palé");
    expect(screen.queryByRole("button", { name: "Eliminar" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Unificar con otra" })).toBeNull();
    expect(screen.getByRole("button", { name: "Dar de baja" })).toBeInTheDocument();
  });

  it("sin permiso de gestión, solo se consulta", async () => {
    permiso.gestionar = false;
    await abrir("Bulto");
    expect(screen.queryByRole("button", { name: "Guardar" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Unificar con otra" })).toBeNull();
  });
});
