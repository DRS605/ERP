import { describe, it, expect, vi, beforeEach } from "vitest";
import { useState } from "react";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";
import { formularioVacio, type FormularioArticulo } from "../lib/articulos";
import type { Fabricante, Marca } from "../lib/marcas";

const { get, post, put, del, permiso } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), permiso: { gestionar: true } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", async (original) => {
  const real = await original<typeof import("../lib/sesion")>();
  return { ...real, sesion: { ...real.sesion, tienePermiso: () => permiso.gestionar } };
});

import { Marcas } from "./Marcas";
import { Fabricantes } from "./Fabricantes";
import { MarcaArticulo } from "../components/MarcaArticulo";

const marca = (id: string, nombre: string, resto: Partial<Marca> = {}): Marca => ({
  id, nombre, sinonimos: null, fabricanteId: null, fabricante: null, propia: false, web: null, observaciones: null, activa: true, articulos: 0, ...resto,
});
const fabricante = (id: string, nombre: string, resto: Partial<Fabricante> = {}): Fabricante => ({
  id, nombre, sinonimos: null, nif: null, direccion: null, codigoPostal: null, poblacion: null, provincia: null, pais: "ES", telefono: null, email: null, web: null, fueraDeLaUe: false,
  responsableNombre: null, responsableDireccion: null, responsableEmail: null, observaciones: null, datosPendientes: [], activo: true, articulos: 0, marcas: [], ...resto,
});
const MARCAS = [
  marca("m1", "Coca-Cola", { fabricanteId: "f1", fabricante: "Cobega", sinonimos: "Coca Cola", articulos: 2 }),
  marca("m2", "Folia", { propia: true, fabricanteId: "f2", fabricante: "Papelera del Ebro" }),
  marca("m3", "Antigua", { activa: false, articulos: 1 }),
];
const FABRICANTES = [
  fabricante("f1", "Cobega", { marcas: ["Coca-Cola"], articulos: 2, email: "info@cobega.example" }),
  fabricante("f2", "Papelera del Ebro", { marcas: ["Folia"], poblacion: "Zaragoza", datosPendientes: ["dirección postal", "email o web"] }),
];
const USO = { total: 1, articulos: [{ id: "a1", codigo: "COLA", nombre: "Cola 33 cl", familia: "Bebidas", marca: "Coca-Cola", fabricante: "Cobega", activo: true }] };

beforeEach(() => {
  permiso.gestionar = true;
  for (const f of [get, post, put, del]) f.mockReset();
  get.mockImplementation((ruta: string) => {
    const base = ruta.split("?")[0];
    if (base === "/marcas") return Promise.resolve(MARCAS);
    if (base === "/fabricantes") return Promise.resolve(FABRICANTES);
    if (ruta.endsWith("/articulos")) return Promise.resolve(USO);
    return Promise.resolve([...MARCAS, ...FABRICANTES].find((x) => ruta.endsWith(`/${x.id}`)));
  });
  post.mockImplementation((ruta: string, cuerpo: object) => Promise.resolve(ruta.endsWith("/baja") ? { ...MARCAS[0], activa: false } : { ...MARCAS[0], ...cuerpo }));
  put.mockImplementation((_: string, cuerpo: object) => Promise.resolve({ ...MARCAS[0], ...cuerpo }));
  del.mockResolvedValue(null);
});

const montar = (pantalla: React.ReactNode) => render(<ProveedorToast>{pantalla}</ProveedorToast>);
const poner = (id: string, value: string) => fireEvent.change(document.getElementById(id)!, { target: { value } });
const valor = (id: string) => (document.getElementById(id) as HTMLInputElement).value;
const pulsar = (name: string | RegExp) => fireEvent.click(screen.getByRole("button", { name }));

describe("Marcas", () => {
  it("lista las de alta y encuentra una por otra forma de escribirla o por su fabricante", async () => {
    montar(<Marcas />);
    expect(await screen.findByText("Folia")).toBeInTheDocument();
    expect(screen.queryByText("Antigua")).toBeNull();
    fireEvent.change(screen.getByLabelText("Buscar marcas"), { target: { value: "COCA COLA" } });
    expect(screen.getByText("Coca-Cola")).toBeInTheDocument();
    expect(screen.queryByText("Folia")).toBeNull();
    fireEvent.change(screen.getByLabelText("Buscar marcas"), { target: { value: "" } });
    pulsar(/Incluir las de baja/);
    expect(screen.getByText("Antigua")).toBeInTheDocument();
  });

  it("se da de alta con su fabricante", async () => {
    montar(<Marcas />);
    await screen.findByText("Folia");
    pulsar("+ Nueva marca");
    pulsar("Guardar");
    expect(await screen.findByText("La marca necesita un nombre.")).toBeInTheDocument();
    poner("mc_nombre", " Orlando ");
    await screen.findByRole("option", { name: "Cobega" });
    poner("mc_fabricante", "f1");
    fireEvent.click(screen.getByLabelText("Marca propia"));
    pulsar("Guardar");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/marcas", { nombre: "Orlando", sinonimos: null, fabricanteId: "f1", propia: true, web: null, observaciones: null }));
    expect(await screen.findByText("Marca «Orlando» dada de alta.")).toBeInTheDocument();
  });

  it("al cambiar el nombre avisa de sus artículos, los enseña y no deja eliminarla", async () => {
    montar(<Marcas />);
    fireEvent.click(await screen.findByText("Coca-Cola"));
    await screen.findByRole("tab", { name: "Datos" });
    poner("mc_nombre", "Coca Cola");
    expect(screen.getByText("Al guardar, cambia también en sus 2 artículos.")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("tab", { name: "Artículos (2)" }));
    expect(within(await screen.findByRole("table", { name: "Artículos de la marca" })).getByText("Cola 33 cl")).toBeInTheDocument();
    pulsar("Eliminar");
    expect(await screen.findByText(/La llevan 2 artículos\. Unifícala con otra o dala de baja/)).toBeInTheDocument();
    expect(del).not.toHaveBeenCalled();
  });

  it("se unifica con otra repetida y se da de baja", async () => {
    montar(<Marcas />);
    fireEvent.click(await screen.findByText("Coca-Cola"));
    await screen.findByRole("tab", { name: "Datos" });
    pulsar("Dar de baja");
    fireEvent.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Dar de baja" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/marcas/m1/baja", {}));
    expect(await screen.findByRole("button", { name: "Reactivar" })).toBeInTheDocument();
    pulsar("Unificar con otra");
    await screen.findByRole("option", { name: "Folia" });
    poner("mm_destino", "m2");
    pulsar("Unificar");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/marcas/m1/unificar/m2", {}));
    expect(await screen.findByText("«Coca-Cola» se ha unificado con «Folia».")).toBeInTheDocument();
  });

  it("sin permiso solo se consulta", async () => {
    permiso.gestionar = false;
    montar(<Marcas />);
    fireEvent.click(await screen.findByText("Coca-Cola"));
    await screen.findByRole("tab", { name: "Datos" });
    expect(screen.queryByRole("button", { name: "Guardar" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Eliminar" })).toBeNull();
  });
});

describe("Fabricantes", () => {
  it("dice qué datos faltan, en la lista y en la ficha, y es el de sus marcas", async () => {
    montar(<Fabricantes />);
    fireEvent.click(await screen.findByText("dirección postal, email o web"));
    expect(await screen.findByText("Para vender sus artículos a distancia falta: dirección postal y email o web.")).toBeInTheDocument();
    pulsar("Eliminar");
    expect(await screen.findByText(/Asignado a la marca Folia\. Unifícalo con otro o dalo de baja/)).toBeInTheDocument();
  });

  it("pide el responsable en la UE solo si está fuera de ella, y completa la provincia en España", async () => {
    montar(<Fabricantes />);
    await screen.findByText("Cobega");
    pulsar("+ Nuevo fabricante");
    expect(valor("fb_pais")).toBe("");
    poner("fb_nombre", "Anatolia Textil");
    poner("fb_pais", "ES");
    poner("fb_codigoPostal", "26540");
    expect(valor("fb_provincia")).toBe("La Rioja");
    expect(document.getElementById("fb_responsableNombre")).toBeNull();
    expect(screen.getByRole("option", { name: "Turquía (TR)" })).toBeInTheDocument();
    poner("fb_pais", "CN");
    poner("fb_responsableNombre", "EU Rep GmbH");
    poner("fb_codigoPostal", "315000");
    poner("fb_provincia", "Zhejiang");
    pulsar("Guardar");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/fabricantes", expect.objectContaining({
      nombre: "Anatolia Textil", pais: "CN", codigoPostal: "315000", provincia: "Zhejiang", responsableNombre: "EU Rep GmbH", email: null,
    })));
  });
});

describe("Marca y fabricante en el artículo", () => {
  function Prueba({ inicial = {}, guardadas }: { inicial?: Partial<FormularioArticulo>; guardadas?: { marca: string | null; fabricante: string | null } }) {
    const [form, setForm] = useState<FormularioArticulo>({ ...formularioVacio(), ...inicial });
    return <MarcaArticulo form={form} onForm={setForm} guardadas={guardadas} />;
  }

  it("propone el fabricante de la marca y lo cambia con ella, pero respeta el que se escribe", async () => {
    render(<Prueba />);
    await waitFor(() => expect(document.querySelectorAll("#ar_marcas option")).toHaveLength(2));
    poner("ar_marca", "coca cola");
    expect(valor("ar_fabricante")).toBe("Cobega");
    poner("ar_marca", "Fol");
    expect(valor("ar_fabricante")).toBe("");
    poner("ar_marca", "Folia");
    expect(valor("ar_fabricante")).toBe("Papelera del Ebro");
    poner("ar_fabricante", "Otro taller");
    poner("ar_marca", "Coca-Cola");
    expect(valor("ar_fabricante")).toBe("Otro taller");
    expect(screen.getByText("Fabricante nuevo: se crea al guardar.")).toBeInTheDocument();
  });

  it("avisa de una marca nueva o de baja, salvo que ya la llevara", async () => {
    const { unmount } = render(<Prueba inicial={{ marca: "Antigua" }} guardadas={{ marca: "Antigua", fabricante: null }} />);
    await waitFor(() => expect(document.querySelectorAll("#ar_marcas option")).toHaveLength(2));
    expect(screen.queryByRole("note")).toBeNull();
    poner("ar_marca", "Nueva");
    expect(screen.getByText("Marca nueva: se crea al guardar.")).toBeInTheDocument();
    unmount();
    render(<Prueba />);
    await waitFor(() => expect(document.querySelectorAll("#ar_marcas option")).toHaveLength(2));
    poner("ar_marca", "antigua");
    expect(screen.getByText("Esta marca está de baja.")).toBeInTheDocument();
  });
});
