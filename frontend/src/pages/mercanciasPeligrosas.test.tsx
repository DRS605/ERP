import { describe, it, expect, vi, beforeEach } from "vitest";
import { useState } from "react";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";
import { formularioVacio, type FormularioArticulo } from "../lib/articulos";
import { textoExencion, type AdrDeArticulo, type ArticuloPeligroso, type ImportacionPeligrosas, type MercanciaPeligrosa } from "../lib/peligrosas";

const { get, post, put, del, permiso } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), permiso: { gestionar: true } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", async (original) => {
  const real = await original<typeof import("../lib/sesion")>();
  return { ...real, sesion: { ...real.sesion, tienePermiso: () => permiso.gestionar } };
});

import { MercanciasPeligrosas } from "./MercanciasPeligrosas";
import { AdrArticulo } from "../components/AdrArticulo";

const PINTURA: MercanciaPeligrosa = {
  id: "m1", numeroOnu: "1263", designacion: "PINTURA", clase: "3", codigoClasificacion: "F1", grupoEmbalaje: "II", etiquetas: "3", categoriaTransporte: 2, codigoTunel: "D/E", cantidadLimitada: "5 L",
  disposicionesEspeciales: "163 367 650", numeroPeligro: null, medida: "Litros", observaciones: null, activa: true, enCarta: "UN 1263 PINTURA, 3, II, (D/E)", pideNombreTecnico: false, admiteCantidadLimitada: true,
  admiteExencion375: false, puntosPorUnidad: 3, articulos: 2,
};
const COBRE: MercanciaPeligrosa = {
  ...PINTURA, id: "m2", numeroOnu: "3082", designacion: "SUSTANCIA LÍQUIDA PELIGROSA PARA EL MEDIO AMBIENTE, N.E.P.", clase: "9", codigoClasificacion: "M6", grupoEmbalaje: "III", etiquetas: "9", categoriaTransporte: 3, codigoTunel: "-",
  disposicionesEspeciales: "274 335 375 601", enCarta: "UN 3082 SUSTANCIA…, 9, III, (-)", pideNombreTecnico: true, admiteExencion375: true, puntosPorUnidad: 1, articulos: 0,
};
const ARTICULO: ArticuloPeligroso = {
  id: "a1", codigo: "ESM", nombre: "Esmalte 0,75 l", familia: "Pinturas", activo: true, mercanciaId: "m1", numeroOnu: "1263", grupoEmbalaje: "II", regimen: "Completo", unidad: "bote", medida: "Litros", cantidad: null,
  cantidadCalculada: false, enCarta: "UN 1263 PINTURA, 3, II, (D/E)", faltan: ["litros por unidad"],
};
const PREVIA: ImportacionPeligrosas = {
  leidas: 4, nuevas: 1, cambian: 1, iguales: 1, noEstan: 0, noTransportables: 2, deBaja: 1,
  sinRelevo: [{ id: "m9", numeroOnu: "2903", designacion: "PLAGUICIDA LÍQUIDO TÓXICO", grupoEmbalaje: "III", articulos: 1 }],
  cambios: [
    { numeroOnu: "1263", designacion: "PINTURA", clase: "3", grupoEmbalaje: "II", nueva: false, cambia: ["túneles"], articulos: 2 },
    { numeroOnu: "3556", designacion: "VEHÍCULO PROPULSADO POR BATERÍA", clase: "9", grupoEmbalaje: null, nueva: true, cambia: [], articulos: 0 },
  ],
  conError: 1, errores: [{ fila: 5, mensaje: "«ABC» no es un número ONU." }], aplicado: false,
};
let comprobado: Partial<AdrDeArticulo>;

beforeEach(() => {
  permiso.gestionar = true;
  comprobado = {};
  for (const f of [get, post, put, del]) f.mockReset();
  get.mockImplementation((ruta: string) => {
    const [base, consulta] = ruta.split("?");
    const q = new URLSearchParams(consulta);
    if (base === "/mercancias-peligrosas/articulos") return Promise.resolve({ total: 1, articulos: [ARTICULO] });
    const suya = [PINTURA, COBRE].find((m) => base.includes(`/${m.id}`));
    if (base.endsWith("/comprobar")) return Promise.resolve({ mercancia: suya, enCarta: suya!.enCarta, cantidadCalculada: null, faltan: [], ...comprobado });
    if (base === "/mercancias-peligrosas") {
      const lista = [PINTURA, COBRE].filter((m) => !q.get("soloEnUso") || m.articulos > 0).filter((m) => !q.get("texto") || `${m.numeroOnu} ${m.designacion}`.toLowerCase().includes(q.get("texto")!.toLowerCase()));
      return Promise.resolve({ enMaestro: 2, total: lista.length, mercancias: lista });
    }
    return Promise.resolve(suya);
  });
  post.mockImplementation((ruta: string, cuerpo: object) =>
    Promise.resolve(ruta.endsWith("/importar") ? { ...PREVIA, aplicado: !(cuerpo as { previsualizar: boolean }).previsualizar } : { ...COBRE, ...cuerpo }));
  put.mockImplementation((_: string, cuerpo: object) => Promise.resolve({ ...PINTURA, ...cuerpo }));
  del.mockResolvedValue(null);
});

const montar = (pantalla: React.ReactNode, ruta = "/mercancias-peligrosas") => render(<MemoryRouter initialEntries={[ruta]}><ProveedorToast>{pantalla}</ProveedorToast></MemoryRouter>);
const campo = (id: string) => document.getElementById(id) as HTMLInputElement;
const poner = (id: string, value: string) => fireEvent.change(campo(id), { target: { value } });
const pulsar = (name: string | RegExp) => fireEvent.click(screen.getByRole("button", { name }));

describe("Mercancías peligrosas", () => {
  it("enseña las que se usan, las busca en todas y dice qué les falta a los artículos", async () => {
    montar(<MercanciasPeligrosas />);
    expect(await screen.findByText("UN 1263")).toBeInTheDocument();
    expect(get).toHaveBeenCalledWith("/mercancias-peligrosas?soloEnUso=true");
    expect(screen.queryByText("UN 3082")).toBeNull();
    pulsar("Todas");
    fireEvent.change(screen.getByLabelText("Buscar mercancías peligrosas"), { target: { value: "3082" } });
    expect(await screen.findByText("UN 3082")).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByText("UN 1263")).toBeNull());

    fireEvent.change(screen.getByLabelText("Buscar mercancías peligrosas"), { target: { value: "" } });
    pulsar("Artículos peligrosos");
    expect(await screen.findByText("Esmalte 0,75 l")).toBeInTheDocument();
    expect(screen.getByText("litros por unidad")).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Buscar artículos"), { target: { value: "laca" } });
    expect(await screen.findByText("Ninguno coincide con la búsqueda.")).toBeInTheDocument();
  });

  it("da de alta una con lo que hace falta y dice lo que no está", async () => {
    montar(<MercanciasPeligrosas />);
    await screen.findByText("UN 1263");
    pulsar("+ Nueva mercancía");
    poner("mp_onu", "UN 3082");
    pulsar("Guardar");
    expect(await screen.findByText("Elige la clase de peligro.")).toBeInTheDocument();
    poner("mp_clase", "9");
    poner("mp_designacion", "SUSTANCIA LÍQUIDA PELIGROSA PARA EL MEDIO AMBIENTE, N.E.P.");
    poner("mp_grupo", "III");
    poner("mp_categoria", "0");
    pulsar("Guardar");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/mercancias-peligrosas", {
      numeroOnu: "UN 3082", designacion: "SUSTANCIA LÍQUIDA PELIGROSA PARA EL MEDIO AMBIENTE, N.E.P.", clase: "9", codigoClasificacion: null, grupoEmbalaje: "III", etiquetas: null, categoriaTransporte: 0, codigoTunel: null,
      cantidadLimitada: null, disposicionesEspeciales: null, numeroPeligro: null, medida: null, observaciones: null, activa: true,
    }));
  });

  it("la ficha dice cómo sale en la carta de porte y no deja eliminar la que se usa", async () => {
    montar(<MercanciasPeligrosas />);
    fireEvent.click(await screen.findByText("UN 1263"));
    expect(await screen.findByText("UN 1263 PINTURA, 3, II, (D/E)")).toBeInTheDocument();
    expect(screen.getByText("Si va sola, hasta 333 litros por vehículo no hacen falta el certificado ADR del conductor ni los paneles naranja.")).toBeInTheDocument();
    pulsar("Eliminar");
    expect(await screen.findByText("No se puede eliminar UN 1263 · II")).toBeInTheDocument();
    expect(del).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("tab", { name: "Artículos (2)" }));
    expect(await screen.findByRole("table", { name: "Artículos con esta mercancía" })).toHaveTextContent("Esmalte 0,75 l");
  });

  it("explica la exención por cantidad de cada categoría", () => {
    const de = (categoriaTransporte: number | null, puntosPorUnidad: number | null) => textoExencion({ categoriaTransporte, puntosPorUnidad, medida: "Kilos" });
    expect(de(null, null)).toBe("");
    expect(de(0, null)).toMatch(/^Con cualquier cantidad/);
    expect(de(1, 50)).toMatch(/hasta 20 kilos/);
    expect(de(4, 0)).toMatch(/^No cuenta/);
  });

  it("importa la lista enseñando antes qué cambia", async () => {
    montar(<MercanciasPeligrosas />);
    await screen.findByText("UN 1263");
    pulsar("Importar");
    const dialogo = await screen.findByRole("dialog");
    fireEvent.change(campo("ip_fichero"), { target: { files: [new File(["x"], "TablaA.xlsx")] } });
    const cambios = await within(dialogo).findByRole("table", { name: "Mercancías que cambian" });
    expect(cambios).toHaveTextContent("Cambia túneles");
    expect(within(dialogo).getByRole("table", { name: "Mercancías en uso que se dan de baja" })).toHaveTextContent("UN 2903 · III");
    expect(within(dialogo).getByText(/no es un número ONU/)).toBeInTheDocument();
    fireEvent.click(within(dialogo).getByLabelText(/Es la lista completa/));
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/mercancias-peligrosas/importar", expect.objectContaining({ listaCompleta: true, anadirNuevas: true, previsualizar: true })));
    fireEvent.click(await within(dialogo).findByRole("button", { name: "Importar 3 mercancías" }));
    expect(await screen.findByText("Mercancías peligrosas al día: 1 nueva, 1 cambiada, 1 de baja.")).toBeInTheDocument();
  });

  it("de solo lectura no deja cambiar nada", async () => {
    permiso.gestionar = false;
    montar(<MercanciasPeligrosas />);
    await screen.findByText("UN 1263");
    expect(screen.queryByRole("button", { name: "+ Nueva mercancía" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Importar" })).toBeNull();
  });
});

describe("Mercancía peligrosa del artículo", () => {
  let ultimo: FormularioArticulo;
  function Prueba({ datos }: { datos?: Partial<FormularioArticulo> }) {
    const [form, setForm] = useState<FormularioArticulo>({ ...formularioVacio(), unidad: "garrafa", ...datos });
    ultimo = form;
    return <AdrArticulo form={form} onForm={setForm} />;
  }

  it("se busca, se elige y pide lo que esa mercancía necesita", async () => {
    comprobado = { faltan: ["nombre técnico", "litros por unidad"] };
    montar(<Prueba />);
    poner("ar_onu", "3082");
    fireEvent.mouseDown(await screen.findByRole("option", { name: /UN 3082/ }));
    expect(ultimo.mercanciaPeligrosaId).toBe("m2");
    expect(await screen.findByText("Falta: nombre técnico, litros por unidad.")).toBeInTheDocument();
    expect(screen.getByLabelText("Litros por garrafa")).toBeInTheDocument();
    expect(screen.queryByLabelText("Peligrosa para el medio ambiente")).toBeNull();
    poner("ar_adr_tecnico", "cobre");
    poner("ar_adr_cantidad", "5");
    await waitFor(() => expect(get).toHaveBeenLastCalledWith("/mercancias-peligrosas/m2/comprobar?regimen=Completo&contaminante=false&nombreTecnico=cobre&cantidad=5&unidad=garrafa"));
  });

  it("solo ofrece las formas de transporte que admite", async () => {
    montar(<Prueba datos={{ mercanciaPeligrosaId: "m1" }} />);
    await screen.findByText("UN 1263 PINTURA, 3, II, (D/E)");
    const formas = () => within(campo("ar_adr_regimen")).getAllByRole("option").map((o) => o.textContent);
    expect(formas()).toEqual(["ADR completo", "Cantidad limitada (LQ)"]);
    expect(campo("ar_adr_tecnico")).toBeNull();
    poner("ar_adr_regimen", "CantidadLimitada");
    expect(screen.getByText("Como mucho, 5 L en cada envase interior.")).toBeInTheDocument();
    expect(screen.queryByText("UN 1263 PINTURA, 3, II, (D/E)")).toBeNull();
  });

  it("dice los litros que se calculan solos y al quitarla no deja nada suyo", async () => {
    comprobado = { cantidadCalculada: 1 };
    montar(<Prueba datos={{ mercanciaPeligrosaId: "m2", adrNombreTecnico: "cobre", adrRegimen: "Exento", unidad: "l" }} />);
    expect(await screen.findByText("Sale de su unidad: 1 litros.")).toBeInTheDocument();
    pulsar("Quitar");
    expect(ultimo).toMatchObject({ mercanciaPeligrosaId: "", adrNombreTecnico: "", adrRegimen: "Completo", adrCantidad: "", adrContaminante: false });
    expect(screen.getByLabelText("Número ONU o designación")).toBeInTheDocument();
  });
});
