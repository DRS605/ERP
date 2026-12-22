import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
const permiso = vi.hoisted(() => ({ gestionar: true }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => permiso.gestionar, token: "t", usuario: null, empresa: { id: "e1", nif: "B1", razonSocial: "Huerta del Sur" } } }));

import { Caracteristicas } from "./Caracteristicas";
import { FichaArticulo } from "./FichaArticulo";
import { FichaFamilia } from "./FichaFamilia";
import { Productos } from "./Productos";
import { ApiError } from "../lib/api";
import { ARTICULO } from "../lib/articulos.fixture";
import { familiaDePrueba } from "../lib/familias.fixture";
import { CALIBRE, CARACTERISTICAS, COLOR, enArticulo, TALLA } from "../lib/caracteristicas.fixture";
import { hoyIso } from "../lib/cartasPorte";
import type { Articulo } from "../lib/articulos";

const deFruta = [{ caracteristicaId: "calibre", obligatoria: true, familiaId: "f1" }];
const FRUTA = familiaDePrueba({ id: "f1", nombre: "Fruta", caracteristicas: [{ caracteristicaId: "calibre", obligatoria: true }], caracteristicasEfectivas: deFruta });
const CITRICOS = familiaDePrueba({
  id: "f2", nombre: "Cítricos", padreId: "f1", rutaCompleta: "Fruta > Cítricos", nivel: 1, caracteristicas: [{ caracteristicaId: "color", obligatoria: false }],
  caracteristicasEfectivas: [...deFruta, { caracteristicaId: "color", obligatoria: false, familiaId: "f2" }],
});
const NARANJA = { ...ARTICULO, familiaId: "f2", familia: "Cítricos", proveedores: [], stockMinimo: 0, stockMaximo: 0, stockSeguridad: 0, plazoEntregaDias: 0 } as unknown as Articulo;
const RUTA = `/productos/${ARTICULO.id}`;
const EN_NARANJA = [
  enArticulo({
    caracteristicaId: "calibre", nombre: "Calibre", obligatoria: true, valor: "72.5", texto: "72,5 mm", desde: "2026-01-01",
    historico: [{ desde: "2026-01-01", valor: "72.5", texto: "72,5 mm" }, { desde: "2025-01-01", valor: "70", texto: "70 mm" }],
  }),
  enArticulo({ caracteristicaId: "color", nombre: "Color" }),
];
const USO = {
  articulos: 3, familias: [{ id: "f2", codigo: "002", rutaCompleta: "Fruta > Cítricos", obligatoria: false, activo: true }],
  valores: [{ valor: "Rojo", articulos: 2 }, { valor: "Azul", articulos: 1 }],
};
const CON_COLOR = [{ productoId: ARTICULO.id, referencia: ARTICULO.referencia, nombre: ARTICULO.nombre, activo: true, valor: "Rojo", texto: "Rojo", numero: null, desde: "2026-01-01" }];

let datos: Record<string, unknown>;
const montar = (hijo: React.ReactNode) => render(<ProveedorToast>{hijo}</ProveedorToast>);
const pestana = (nombre: string | RegExp) => fireEvent.click(screen.getByRole("tab", { name: nombre }));
const escribir = (etiqueta: string | RegExp, value: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value } });
const boton = (nombre: string | RegExp) => fireEvent.click(screen.getByRole("button", { name: nombre }));
const llamadas = (f: typeof put) => f.mock.calls.map(([ruta, cuerpo]) => [ruta, cuerpo]);

beforeEach(() => {
  permiso.gestionar = true;
  localStorage.clear();
  for (const f of [get, post, put, del]) f.mockReset();
  datos = {
    "/caracteristicas": CARACTERISTICAS, "/caracteristicas/color/uso": USO, "/caracteristicas/color/articulos": CON_COLOR, "/familias": [FRUTA, CITRICOS],
    [`${RUTA}/caracteristicas`]: EN_NARANJA, [`${RUTA}/composicion`]: { productoId: ARTICULO.id, esCompuesto: false, costeTotal: 0, componentes: [] },
    [`${RUTA}/cuentas`]: { cuentas: [], heredadas: [] },
    "/productos/buscar": { elementos: [NARANJA], total: 1, pagina: 1, tamanoPagina: 200 }, "/productos/siguiente-codigo": { codigo: "002" },
  };
  get.mockImplementation((ruta: string) => Promise.resolve(datos[ruta.split("?")[0]] ?? (ruta.endsWith("/cuentas") ? { cuentas: [], heredadas: [] } : [])));
  put.mockResolvedValue(null);
  post.mockResolvedValue(null);
  del.mockResolvedValue(undefined);
});

describe("Maestro de características", () => {
  const abrir = async (nombre: string) => {
    montar(<Caracteristicas />);
    fireEvent.click(await screen.findByText(nombre));
    await screen.findByRole("tab", { name: "Datos" });
  };

  it("lista las activas con su tipo y sus valores, y las de baja si se piden", async () => {
    montar(<Caracteristicas />);
    expect(await screen.findByText("S · M · L")).toBeInTheDocument();
    expect(screen.getByText("mm, de 5 a 90")).toBeInTheDocument();
    expect(screen.queryByText("Colección")).not.toBeInTheDocument();
    boton(/Incluir las de baja/);
    expect(screen.getByText("Colección")).toBeInTheDocument();
  });

  it("da de alta un número con su unidad y sus límites", async () => {
    montar(<Caracteristicas />);
    await screen.findByText("Talla");
    boton("+ Nueva característica");
    expect(await screen.findByRole("tab", { name: "Valores" })).toBeInTheDocument();
    escribir(/^Nombre/, "Grados Brix");
    escribir("Tipo", "Numero");
    expect(screen.queryByRole("tab", { name: "Valores" })).not.toBeInTheDocument();
    escribir("Unidad", "°Bx");
    escribir("Decimales", "1");
    escribir("Mínimo", "7,5");
    boton("Guardar");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/caracteristicas", {
      nombre: "Grados Brix", tipo: "Numero", valores: [], admiteValoresNuevos: false, unidad: "°Bx", decimales: 1, minimo: 7.5, maximo: null, observaciones: null,
    }));
  });

  it("cambia de nombre un valor también en sus artículos, y solo quita los que no tiene ninguno", async () => {
    post.mockResolvedValue({ caracteristica: COLOR, valor: "Granate", articulos: 2 });
    await abrir("Color");
    pestana("Valores (2)");
    expect(await screen.findByRole("button", { name: "Quitar Rojo" })).toBeDisabled();
    escribir("Valor 1", "Granate");
    expect(screen.getByText("«Rojo» cambia también en 2 artículos.")).toBeInTheDocument();
    escribir(/Valores nuevos/, "Verde, azul");
    boton("Añadir");
    expect(screen.getByText("Ya estaba: azul.")).toBeInTheDocument();
    boton("Subir Verde");
    boton("Guardar");
    await waitFor(() => expect(put).toHaveBeenCalled());
    expect(llamadas(post)).toEqual([["/caracteristicas/color/valores/cambiar", { de: "Rojo", a: "Granate" }]]);
    expect(put).toHaveBeenCalledWith("/caracteristicas/color", expect.objectContaining({ valores: ["Granate", "Verde", "Azul"], admiteValoresNuevos: true }));
    expect(await screen.findByText("Característica guardada. El valor ha cambiado en 2 artículos.")).toBeInTheDocument();
  });

  it("con artículos no cambia de tipo; enseña quién la lleva y, si está en uso, propone la baja", async () => {
    del.mockRejectedValue(new ApiError("«Color» la llevan 1 familia y 3 artículos. Puedes darla de baja.", 409, "caracteristica.en_uso"));
    await abrir("Color");
    await screen.findByRole("tab", { name: "Artículos (3)" });
    expect(screen.getByLabelText("Tipo")).toBeDisabled();
    pestana("Familias (1)");
    expect(screen.getByText("Fruta > Cítricos")).toBeInTheDocument();
    pestana("Artículos (3)");
    expect(await screen.findByText(ARTICULO.nombre)).toBeInTheDocument();
    boton("Eliminar");
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Eliminar" }));
    expect(await screen.findByText(/la llevan 1 familia y 3 artículos/)).toBeInTheDocument();
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Dar de baja" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/caracteristicas/color/baja", {}));
  });

  it("sin permiso para gestionar artículos no se toca nada", async () => {
    permiso.gestionar = false;
    await abrir("Color");
    pestana("Valores (2)");
    expect(screen.queryByRole("button", { name: "Guardar" })).not.toBeInTheDocument();
    expect(screen.queryByLabelText(/Valores nuevos/)).not.toBeInTheDocument();
  });
});

describe("Características de una familia", () => {
  it("enseña las que hereda, añade las suyas en orden y cambia si una heredada es obligatoria", async () => {
    montar(<FichaFamilia familia={CITRICOS} onCerrar={vi.fn()} onGuardado={vi.fn()} onCambio={vi.fn()} />);
    pestana("Características");
    expect(await screen.findByText("de Fruta")).toBeInTheDocument();
    expect(screen.getByLabelText("Calibre obligatoria")).toBeChecked();
    fireEvent.click(screen.getByLabelText("Calibre obligatoria"));
    const anadir = screen.getByLabelText("Añadir característica");
    expect(within(anadir).queryByText("Colección")).not.toBeInTheDocument();
    fireEvent.change(anadir, { target: { value: "eco" } });
    boton("Subir Ecológico");
    fireEvent.click(screen.getByLabelText("Ecológico obligatoria"));
    boton("Guardar");
    await waitFor(() => expect(put).toHaveBeenCalledWith("/familias/f2", expect.objectContaining({
      caracteristicas: [{ caracteristicaId: "eco", obligatoria: true }, { caracteristicaId: "color", obligatoria: false }, { caracteristicaId: "calibre", obligatoria: false }],
    })));
  });
});

describe("Características de un artículo", () => {
  const abrir = async (articulo: Articulo | null = NARANJA) => {
    const onGuardado = vi.fn();
    montar(<FichaArticulo articulo={articulo} onCerrar={vi.fn()} onGuardado={onGuardado} onCambio={vi.fn()} />);
    pestana("Características");
    return onGuardado;
  };

  it("guarda solo los valores cambiados, desde el día que se diga", async () => {
    const onGuardado = await abrir();
    expect(await screen.findByLabelText(/^Calibre \(mm\)/)).toHaveValue("72,5");
    expect(screen.queryByLabelText("Valen desde")).not.toBeInTheDocument();
    escribir("Color", "Rojo");
    expect(screen.getByLabelText("Valen desde")).toHaveValue(hoyIso());
    escribir("Valen desde", "2026-03-01");
    boton("Guardar");
    await waitFor(() => expect(onGuardado).toHaveBeenCalled());
    expect(put).toHaveBeenCalledWith(`${RUTA}/caracteristicas`, { desde: "2026-03-01", valores: [{ caracteristicaId: "color", valor: "Rojo" }] });
  });

  it("no guarda sin una obligatoria, y sin cambios no toca las características", async () => {
    const onGuardado = await abrir();
    fireEvent.change(await screen.findByLabelText(/^Calibre/), { target: { value: "" } });
    boton("Guardar");
    expect(await screen.findByText("Falta «Calibre»: es obligatoria en su familia.")).toBeInTheDocument();
    expect(put).not.toHaveBeenCalled();
    fireEvent.change(screen.getByLabelText(/^Calibre/), { target: { value: "72,5" } });
    boton("Guardar");
    await waitFor(() => expect(onGuardado).toHaveBeenCalled());
    expect(llamadas(put).some(([ruta]) => ruta === `${RUTA}/caracteristicas`)).toBe(false);
  });

  it("un artículo nuevo pide las de la familia que se elige y admite otras", async () => {
    await abrir(null);
    expect(await screen.findByText(/Ni su familia lleva características/)).toBeInTheDocument();
    pestana("Datos");
    escribir(/^Nombre/, "Mandarina");
    escribir("Familia", "f2");
    pestana("Características");
    expect(screen.getByLabelText(/^Calibre/)).toHaveValue("");
    escribir("Añadir característica", "eco");
    escribir("Ecológico", "Sí");
    escribir(/^Calibre/, "60");
    post.mockResolvedValue({ ...NARANJA, id: "p9", referencia: "002" });
    boton("Guardar");
    await waitFor(() => expect(put).toHaveBeenCalledWith("/productos/p9/caracteristicas", { desde: null, valores: [{ caracteristicaId: "calibre", valor: "60" }, { caracteristicaId: "eco", valor: "Sí" }] }));
  });

  it("corrige el histórico aparte de la ficha", async () => {
    put.mockResolvedValue([EN_NARANJA[1]]);
    await abrir();
    fireEvent.click(await screen.findByRole("button", { name: "Histórico de Calibre" }));
    const dialogo = within(screen.getByRole("dialog", { name: "Calibre (mm): histórico" }));
    expect(dialogo.getByLabelText("Valor 2")).toHaveValue("70");
    fireEvent.click(dialogo.getByRole("button", { name: "Quitar el valor 2" }));
    fireEvent.click(dialogo.getByRole("button", { name: "+ Añadir valor" }));
    fireEvent.click(dialogo.getByRole("button", { name: "Guardar" }));
    expect(await dialogo.findByText("Indica desde qué día vale cada valor.")).toBeInTheDocument();
    fireEvent.change(dialogo.getByLabelText("Desde 1"), { target: { value: "2026-05-01" } });
    fireEvent.change(dialogo.getByLabelText("Valor 1"), { target: { value: "80" } });
    fireEvent.click(dialogo.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith(`${RUTA}/caracteristicas/calibre`, { valores: [{ desde: "2026-05-01", valor: "80" }, { desde: "2026-01-01", valor: "72,5" }] }));
    await waitFor(() => expect(screen.getByLabelText(/^Calibre/)).toHaveValue(""));
  });
});

describe("Variantes por combinación de características", () => {
  const M_ROJO = {
    ...NARANJA, id: "v1", referencia: "CAM-0001", productoPadreId: ARTICULO.id, variante: "M · Rojo", activo: true,
    atributos: [{ caracteristicaId: "talla", nombre: "Talla", valor: "M" }, { caracteristicaId: "color", nombre: "Color", valor: "Rojo" }],
  };
  const abrir = async () => {
    montar(<FichaArticulo articulo={NARANJA} onCerrar={vi.fn()} onGuardado={vi.fn()} onCambio={vi.fn()} />);
    pestana("Variantes");
    await screen.findByText("Variantes nuevas");
  };
  const eje = (nombre: string) => within(screen.getByRole("group", { name: nombre }));

  it("propone las características que ya las distinguen y crea las combinaciones que faltan", async () => {
    datos[`${RUTA}/variantes`] = [M_ROJO];
    await abrir();
    const tabla = within(await screen.findByRole("table", { name: "Variantes" }));
    expect(tabla.getByRole("columnheader", { name: "Talla" })).toBeInTheDocument();
    expect(tabla.getByText("Rojo")).toBeInTheDocument();
    fireEvent.click(eje("Talla").getByRole("button", { name: "Todos" }));
    expect(screen.getByRole("button", { name: "Crear variante" })).toBeDisabled();
    fireEvent.click(eje("Color").getByLabelText("Rojo"));
    fireEvent.change(eje("Color").getByLabelText("Otro valor de Color"), { target: { value: "Verde" } });
    fireEvent.click(eje("Color").getByRole("button", { name: "Añadir" }));
    expect(screen.getByText("Una de las combinaciones ya existe y no cambia.")).toBeInTheDocument();
    escribir("Precio de venta", "12,5");
    post.mockResolvedValue({ creadas: [{ ...M_ROJO, id: "v2", referencia: "CAM-0002" }, { ...M_ROJO, id: "v3", referencia: "CAM-0003" }], yaExistian: ["M · Rojo"] });
    boton("Crear 5 variantes");
    expect(await screen.findByText("2 variantes creadas.")).toBeInTheDocument();
    expect(post).toHaveBeenCalledWith(`${RUTA}/variantes/combinar`, expect.objectContaining({
      ejes: [{ caracteristicaId: "talla", valores: ["S", "M", "L"] }, { caracteristicaId: "color", valores: ["Rojo", "Verde"] }], precioUnitario: 12.5,
    }));
    expect(screen.getByText("CAM-0003")).toBeInTheDocument();
  });

  it("una sola puede llevar su código, y se da de alta una característica sin salir", async () => {
    await abrir();
    boton("+ Nueva característica");
    const dialogo = within(screen.getByRole("dialog", { name: "Nueva característica" }));
    fireEvent.change(dialogo.getByLabelText("Nombre"), { target: { value: "Formato" } });
    fireEvent.change(dialogo.getByLabelText(/^Valores/), { target: { value: "1,5 L" } });
    post.mockResolvedValue({ ...TALLA, id: "formato", nombre: "Formato", valores: ["1,5 L"], admiteValoresNuevos: true });
    fireEvent.click(dialogo.getByRole("button", { name: "Crear" }));
    expect(await screen.findByRole("group", { name: "Formato" })).toBeInTheDocument();
    expect(post).toHaveBeenCalledWith("/caracteristicas", { nombre: "Formato", valores: ["1,5 L"], admiteValoresNuevos: true });
    escribir("Código", "AGUA-15");
    post.mockResolvedValue({ ...M_ROJO, referencia: "AGUA-15" });
    boton("Crear variante");
    expect(await screen.findByText("Variante AGUA-15 creada.")).toBeInTheDocument();
    expect(post).toHaveBeenLastCalledWith(`${RUTA}/variantes`, expect.objectContaining({ atributos: [{ caracteristicaId: "formato", valor: "1,5 L" }], referencia: "AGUA-15" }));
  });
});

describe("Artículos por características", () => {
  it("ve una como columna, busca por su valor y la recuerda", async () => {
    const { unmount } = montar(<Productos />);
    await screen.findByText(ARTICULO.nombre);
    await waitFor(() => expect(within(screen.getByLabelText("Ver característica")).getByText("Color")).toBeInTheDocument());
    escribir("Ver característica", "color");
    expect(await screen.findByRole("cell", { name: "Rojo" })).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Color"), { target: { value: "Azul" } });
    await waitFor(() => expect(get.mock.calls.some(([r]) => String(r).includes(`caracteristica=${encodeURIComponent("color:Azul")}`))).toBe(true));
    escribir("Ver característica", CALIBRE.id);
    expect(await screen.findByLabelText("Calibre (mm)")).toBeInTheDocument();
    boton("Quitar Calibre");
    unmount();
    montar(<Productos />);
    expect(await screen.findByRole("cell", { name: "Rojo" })).toBeInTheDocument();
    expect(screen.getByLabelText("Color")).toHaveValue("");
  });
});
