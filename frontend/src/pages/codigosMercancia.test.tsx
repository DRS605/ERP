import { describe, it, expect, vi, beforeEach } from "vitest";
import { useState } from "react";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";
import { formularioVacio, type FormularioArticulo } from "../lib/articulos";
import type { CodigoMercancia, ImportacionMercancias, MercanciaDeArticulo } from "../lib/mercancias";

const { get, post, put, del, permiso } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), permiso: { gestionar: true } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", async (original) => {
  const real = await original<typeof import("../lib/sesion")>();
  return { ...real, sesion: { ...real.sesion, tienePermiso: () => permiso.gestionar } };
});

import { CodigosMercancia } from "./CodigosMercancia";
import { MercanciaArticulo } from "../components/CampoMercancia";

const codigo = (id: string, cifras: string, resto: Partial<CodigoMercancia> = {}): CodigoMercancia => ({
  id, codigo: cifras, descripcion: null, unidadSuplementaria: null, nombreUnidad: null, vigenteHasta: null, caducado: false, observaciones: null, articulos: 0, familias: 0, ...resto,
});
const VINO = codigo("c1", "22042138", { descripcion: "Vino de uvas frescas › En recipientes ≤ 2 l › Los demás", unidadSuplementaria: "l", nombreUnidad: "Litro", articulos: 2, familias: 1 });
const VIEJO = codigo("c2", "49019900", { descripcion: "Libros › Los demás", vigenteHasta: "2025-12-31", caducado: true, articulos: 1 });
const LIBRE = codigo("c3", "48196000", { descripcion: "Cartonajes de oficina" });
const COMPROBADO: MercanciaDeArticulo = {
  codigo: "22042138", valido: true, enMaestro: true, descripcion: VINO.descripcion, unidadSuplementaria: "l", nombreUnidad: "Litro", factorCalculado: null, vigenteHasta: null, caducado: false,
};
const INCOMPLETO = {
  id: "a1", codigo: "VINO", nombre: "Vino tinto 75 cl", familia: "Vinos", activo: true, codigoMercancia: "22042138", pesoNeto: null, paisOrigen: null, unidad: "botella", unidadSuplementaria: "l", factor: null, factorCalculado: false,
  faltan: ["peso neto", "país de origen", "litros por botella"],
};
const PREVIA: ImportacionMercancias = {
  leidos: 3, nuevos: 1, cambian: 1, iguales: 1, noEstan: 0, terminan: 1,
  sinRelevo: [{ id: "c2", codigo: "49019900", descripcion: "Libros", articulos: 1, familias: 0 }],
  cambios: [
    { codigo: "22042138", descripcion: "Vino", unidadSuplementaria: "l", nuevo: false, unidadAnterior: "p/st", articulos: 2 },
    { codigo: "85171300", descripcion: "Teléfonos inteligentes", unidadSuplementaria: "p/st", nuevo: true, unidadAnterior: null, articulos: 0 },
  ],
  conError: 1, errores: [{ fila: 5, mensaje: "«ABC» no es un código de mercancía." }], aplicado: false,
};
let comprobado: MercanciaDeArticulo;

beforeEach(() => {
  permiso.gestionar = true;
  comprobado = COMPROBADO;
  for (const f of [get, post, put, del]) f.mockReset();
  get.mockImplementation((ruta: string) => {
    const [base, consulta] = ruta.split("?");
    const q = new URLSearchParams(consulta);
    if (base === "/codigos-mercancia/unidades") return Promise.resolve([{ codigo: "l", nombre: "Litro" }, { codigo: "p/st", nombre: "Número de unidades" }]);
    if (base === "/codigos-mercancia/comprobar") return Promise.resolve({ ...comprobado, codigo: q.get("codigo") });
    if (base === "/codigos-mercancia/incompletos") return Promise.resolve({ total: 1, articulos: [INCOMPLETO] });
    if (base.endsWith("/uso")) return Promise.resolve({ articulos: { total: 1, articulos: [INCOMPLETO] }, familias: [{ id: "f1", codigo: "VIN", nombre: "Vinos" }] });
    if (base === "/codigos-mercancia") {
      const lista = [VINO, VIEJO, LIBRE].filter((c) => !q.get("soloEnUso") || c.articulos + c.familias > 0).filter((c) => !q.get("texto") || `${c.codigo} ${c.descripcion}`.toLowerCase().includes(q.get("texto")!.toLowerCase()));
      return Promise.resolve({ enMaestro: 3, total: lista.length, codigos: lista });
    }
    return Promise.resolve([VINO, VIEJO, LIBRE].find((c) => ruta.endsWith(`/${c.id}`)));
  });
  post.mockImplementation((ruta: string, cuerpo: object) =>
    Promise.resolve(ruta.endsWith("/importar") ? { ...PREVIA, aplicado: !(cuerpo as { previsualizar: boolean }).previsualizar } : { ...LIBRE, ...cuerpo }));
  put.mockImplementation((_: string, cuerpo: object) => Promise.resolve({ ...VINO, ...cuerpo }));
  del.mockResolvedValue(null);
});

const montar = (pantalla: React.ReactNode, ruta = "/codigos-mercancia") => render(<MemoryRouter initialEntries={[ruta]}><ProveedorToast>{pantalla}</ProveedorToast></MemoryRouter>);
const campo = (id: string) => document.getElementById(id) as HTMLInputElement;
const poner = (id: string, value: string) => fireEvent.change(campo(id), { target: { value } });
const pulsar = (name: string | RegExp) => fireEvent.click(screen.getByRole("button", { name }));
const pestana = (name: RegExp) => fireEvent.click(screen.getByRole("tab", { name }));

describe("Códigos de mercancía", () => {
  it("enseña los que se usan y busca en todos por sus cifras o por la descripción", async () => {
    montar(<CodigosMercancia />);
    expect(await screen.findByText("2204 21 38")).toBeInTheDocument();
    // La descripción se resume sin quedarse en «Los demás».
    expect(screen.getByText("En recipientes ≤ 2 l › Los demás")).toBeInTheDocument();
    expect(screen.getByText("Vino de uvas frescas")).toBeInTheDocument();
    expect(screen.getByText("Caducado")).toBeInTheDocument();
    expect(screen.queryByText("4819 60 00")).toBeNull();
    pulsar("Todos");
    fireEvent.change(screen.getByLabelText("Buscar códigos"), { target: { value: "cartonajes" } });
    expect(await screen.findByText("4819 60 00")).toBeInTheDocument();
    expect(screen.queryByText("2204 21 38")).toBeNull();
    expect(get).toHaveBeenCalledWith("/codigos-mercancia?texto=cartonajes");
  });

  it("enseña los artículos a los que les falta algo para declararlos", async () => {
    montar(<CodigosMercancia />);
    await screen.findByText("2204 21 38");
    pulsar("Artículos incompletos");
    const fila = (await screen.findByText("Vino tinto 75 cl")).closest("tr")!;
    expect(fila).toHaveTextContent("peso neto, país de origen, litros por botella");
    fireEvent.change(screen.getByLabelText("Buscar artículos"), { target: { value: "cerveza" } });
    expect(screen.queryByText("Vino tinto 75 cl")).toBeNull();
  });

  it("se da de alta con el código escrito de cualquier forma", async () => {
    montar(<CodigosMercancia />);
    await screen.findByText("2204 21 38");
    pulsar("+ Nuevo código");
    poner("mn_codigo", "8517.13");
    pulsar("Guardar");
    expect(await screen.findByText(/tiene 8 cifras/)).toBeInTheDocument();
    poner("mn_codigo", "8517.13.00");
    fireEvent.blur(campo("mn_codigo"));
    expect(campo("mn_codigo").value).toBe("8517 13 00");
    await screen.findByRole("option", { name: "p/st · Número de unidades" });
    poner("mn_unidad", "p/st");
    pulsar("Guardar");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/codigos-mercancia", { codigo: "85171300", descripcion: null, unidadSuplementaria: "p/st", vigenteHasta: null, observaciones: null }));
  });

  it("avisa de a quién cambia, enseña quién lo lleva y no deja eliminarlo si se usa", async () => {
    montar(<CodigosMercancia />);
    fireEvent.click(await screen.findByText("2204 21 38"));
    await waitFor(() => expect(campo("mn_codigo").value).toBe("2204 21 38"));
    poner("mn_codigo", "2204 21 39");
    expect(screen.getByText("Al guardar, cambia también en 2 artículos y 1 familia.")).toBeInTheDocument();
    await screen.findByRole("option", { name: "p/st · Número de unidades" });
    poner("mn_unidad", "p/st");
    expect(screen.getByText(/eran de la otra unidad/)).toBeInTheDocument();
    pestana(/Artículos \(2\)/);
    expect(await screen.findByRole("button", { name: "Vino tinto 75 cl" })).toBeInTheDocument();
    pestana(/Familias \(1\)/);
    expect(screen.getByRole("button", { name: "Vinos" })).toBeInTheDocument();
    pulsar("Eliminar");
    expect(screen.getByText(/Sustitúyelo antes por otro/)).toBeInTheDocument();
    expect(del).not.toHaveBeenCalled();
  });

  it("se sustituye por otro que siga valiendo", async () => {
    montar(<CodigosMercancia />);
    fireEvent.click(await screen.findByText("4901 99 00"));
    await waitFor(() => expect(campo("mn_codigo").value).toBe("4901 99 00"));
    pulsar("Sustituir por otro");
    poner("mn_destino", "4");
    fireEvent.mouseDown(await screen.findByRole("option", { name: /4819 60 00/ }));
    const dialogo = screen.getByRole("dialog", { name: "Sustituir el código 4901 99 00" });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Sustituir" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/codigos-mercancia/c2/sustituir/c3", {}));
    expect(await screen.findByText("El código 4901 99 00 se ha sustituido por el 4819 60 00.")).toBeInTheDocument();
  });

  it("importa la nomenclatura enseñando antes lo que cambia y lo que deja de valer", async () => {
    montar(<CodigosMercancia />);
    await screen.findByText("2204 21 38");
    pulsar("Importar");
    fireEvent.change(campo("im_fichero"), { target: { files: [new File(["x"], "Estruc_NC2026.xlsx")] } });
    const dialogo = screen.getByRole("dialog", { name: "Importar códigos de mercancía" });
    const cambios = await within(dialogo).findByRole("table", { name: "Códigos que cambian" });
    expect(within(cambios).getByText("8517 13 00").closest("tr")).toHaveTextContent("Nuevo");
    expect(within(dialogo).getByRole("table", { name: "Códigos en uso que dejan de valer" })).toHaveTextContent("4901 99 00");
    expect(within(dialogo).getByText(/Fila 5:/)).toBeInTheDocument();
    fireEvent.click(within(dialogo).getByLabelText(/nomenclatura completa/));
    // El año sale del nombre del fichero.
    expect((within(dialogo).getByLabelText("Año de la nomenclatura") as HTMLInputElement).value).toBe("2026");
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/codigos-mercancia/importar", expect.objectContaining({ anio: 2026, anadirNuevos: true, previsualizar: true })));
    fireEvent.click(await within(dialogo).findByRole("button", { name: "Importar 3 códigos" }));
    expect(await screen.findByText("Códigos al día: 1 nuevo, 1 cambiado, 1 que deja de valer.")).toBeInTheDocument();
    expect(post).toHaveBeenLastCalledWith("/codigos-mercancia/importar", expect.objectContaining({ anio: 2026, previsualizar: false }));
  });

  it("de solo lectura no deja cambiar nada", async () => {
    permiso.gestionar = false;
    montar(<CodigosMercancia />);
    await screen.findByText("2204 21 38");
    expect(screen.queryByRole("button", { name: "+ Nuevo código" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Importar" })).toBeNull();
  });
});

describe("Código de mercancía del artículo", () => {
  let ultimo: FormularioArticulo;
  function Prueba({ datos }: { datos?: Partial<FormularioArticulo> }) {
    const [form, setForm] = useState<FormularioArticulo>({ ...formularioVacio(), unidad: "botella", ...datos });
    ultimo = form;
    return <MercanciaArticulo form={form} onForm={setForm} />;
  }

  it("se busca escribiendo, se elige y pide las unidades suplementarias", async () => {
    montar(<Prueba />);
    fireEvent.focus(campo("ar_nc"));
    poner("ar_nc", "vino");
    const opcion = await screen.findByRole("option", { name: /2204 21 38/ });
    expect(opcion).toHaveTextContent("Vino de uvas frescas");
    fireEvent.keyDown(campo("ar_nc"), { key: "ArrowDown" });
    fireEvent.keyDown(campo("ar_nc"), { key: "Enter" });
    expect(ultimo.codigoIntrastat).toBe("22042138");
    expect(campo("ar_nc").value).toBe("2204 21 38");
    expect(await screen.findByLabelText("Unidades suplementarias (l por botella)")).toBeInTheDocument();
    poner("ar_factor", "0,75");
    expect(ultimo.factorSuplementario).toBe("0,75");
  });

  it("dice cuántas salen si se pueden calcular", async () => {
    comprobado = { ...COMPROBADO, factorCalculado: 0.75 };
    montar(<Prueba datos={{ codigoIntrastat: "22042138" }} />);
    expect(await screen.findByText("Sale de su unidad o de su peso: 0,75 l.")).toBeInTheDocument();
  });

  it("al abrirlo conserva lo escrito, y lo quita si el código nuevo se cuenta en otra unidad", async () => {
    montar(<Prueba datos={{ codigoIntrastat: "22042138", factorSuplementario: "0,75" }} />);
    await screen.findByLabelText("Unidades suplementarias (l por botella)");
    expect(ultimo.factorSuplementario).toBe("0,75");
    comprobado = { ...COMPROBADO, unidadSuplementaria: "p/st", nombreUnidad: "Número de unidades" };
    poner("ar_nc", "85171300");
    await screen.findByLabelText("Unidades suplementarias (p/st por botella)");
    expect(ultimo.factorSuplementario).toBe("");
  });

  it("avisa de uno caducado y de uno que no está", async () => {
    comprobado = { ...COMPROBADO, unidadSuplementaria: null, caducado: true, vigenteHasta: "2025-12-31" };
    montar(<Prueba datos={{ codigoIntrastat: "49019900" }} />);
    expect(await screen.findByText(/dejó de valer el 31\/12\/2025/)).toBeInTheDocument();
    comprobado = { ...COMPROBADO, enMaestro: false, descripcion: null, unidadSuplementaria: null };
    poner("ar_nc", "49019901");
    expect(await screen.findByText(/se da de alta al guardar/)).toBeInTheDocument();
    poner("ar_nc", "4901");
    expect(screen.getByText(/Tiene 8 cifras/)).toBeInTheDocument();
  });
});
