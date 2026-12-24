import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { CatalogoArticulos, consultaCatalogo } from "../components/CatalogoArticulos";
import { EtiquetasArticulos } from "../components/EtiquetasArticulos";
import { etiquetasDe } from "../components/RecibirPedidoCompra";
import { SelectorVarios } from "../components/SelectorVarios";
import { copiasPorExistencias, filasIniciales, medidaDeRollo, opcionesRecordadas, rolloDe, type ArticuloParaEtiquetar } from "../lib/etiquetas";
import type { Pedido } from "../lib/pedidosCompra";
import { CodigosBarras } from "./CodigosBarras";

const { get, post, archivo } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true } }));

const ZUMO: ArticuloParaEtiquetar = {
  id: "z", codigo: "ZUMO", nombre: "Zumo de naranja", stock: 30, seguimiento: "Lote",
  unidades: [{ unidad: "ud", factor: 1, codigoBarras: "8410000000016" }, { unidad: "caja", factor: 12, codigoBarras: "18410000000013" }],
};
const TORNILLO: ArticuloParaEtiquetar = { id: "t", codigo: "TOR", nombre: "Tornillo", stock: 0, seguimiento: "Ninguno", unidades: [{ unidad: "ud", factor: 1, codigoBarras: null }] };
const FORMATOS = [
  { codigo: "70x37", nombre: "70 × 37 mm · 24 por hoja", columnas: 3, filas: 8, ancho: 70, alto: 37, porHoja: 24, esRollo: false },
  { codigo: "rollo-58x40", nombre: "Rollo de 58 × 40 mm", columnas: 1, filas: 1, ancho: 58, alto: 40, porHoja: 1, esRollo: true },
];

beforeEach(() => {
  localStorage.clear();
  URL.createObjectURL = vi.fn(() => "blob:x");
  URL.revokeObjectURL = vi.fn();
  get.mockReset().mockImplementation((ruta: string) => Promise.resolve(ruta.endsWith("/formatos") ? FORMATOS : []));
  post.mockReset().mockImplementation((ruta: string, cuerpo: { lineas?: { copias: number }[] }) =>
    Promise.resolve(ruta.endsWith("/articulos") ? [ZUMO, TORNILLO] : { etiquetas: (cuerpo.lineas ?? []).reduce((n, l) => n + l.copias, 0), hojas: 1, avisos: ["Sin código de barras, lleva su código de artículo en barras: Tornillo."], muestra: "AAAA" }));
  archivo.mockReset().mockResolvedValue(new Blob());
});

describe("Qué se etiqueta", () => {
  it("empieza con una de cada, o con lo que se ha pedido", () => {
    expect(filasIniciales([ZUMO, TORNILLO]).map((f) => [f.articulo.id, f.unidad, f.copias])).toEqual([["z", "ud", "1"], ["t", "ud", "1"]]);
    const pedidas = [{ productoId: "z", unidad: "Caja", copias: 2, lote: "L1", caducidad: "2027-03-31T00:00:00" }, { productoId: "z", copias: 1.5 }];
    expect(filasIniciales([ZUMO], pedidas)).toMatchObject([{ unidad: "caja", copias: "2", lote: "L1", caducidad: "2027-03-31" }, { unidad: "ud", copias: "2" }]);
  });

  it("si ya no se maneja en la unidad en la que llegó, se etiqueta cada una", () => {
    expect(filasIniciales([ZUMO], [{ productoId: "z", unidad: "Saco", factor: 5, copias: 3 }])[0]).toMatchObject({ unidad: "ud", copias: "15" });
  });

  it("por existencias: todas las unidades, pero solo las cajas que se llenan", () => {
    const [unidades, cajas] = filasIniciales([ZUMO], [{ productoId: "z" }, { productoId: "z", unidad: "caja" }]);
    expect([copiasPorExistencias(unidades), copiasPorExistencias(cajas)]).toEqual([30, 2]);
  });

  it("lo recibido lleva el lote y la caducidad con que ha entrado", () => {
    const pedido = { lineas: [{ id: "l1", productoId: "z", unidad: "caja", factorUnidad: 12 }, { id: "l2", productoId: "t" }, { id: "l3", productoId: null }] } as unknown as Pedido;
    const lotes = [{ codigo: "A", cantidad: 2, caducidad: "2027-01-31" }, { codigo: "B", cantidad: 1, caducidad: null }];
    expect(etiquetasDe([{ lineaPedidoId: "l1", productoId: "z", cantidad: 3, lotes }, { lineaPedidoId: "l2", productoId: "t", cantidad: 5, lotes: [] }, { lineaPedidoId: "l3", productoId: null, cantidad: 1, lotes: null }], pedido))
      .toEqual([
        { productoId: "z", unidad: "caja", factor: 12, copias: 2, lote: "A", caducidad: "2027-01-31" },
        { productoId: "z", unidad: "caja", factor: 12, copias: 1, lote: "B", caducidad: null },
        { productoId: "t", unidad: undefined, factor: undefined, copias: 5 },
      ]);
  });

  it("un rollo puede tener cualquier medida", () => {
    expect(rolloDe("62,5", " 29 ")).toBe("rollo-62.5x29");
    expect(medidaDeRollo("rollo-62.5x29")).toEqual({ ancho: "62.5", alto: "29" });
    expect(medidaDeRollo("70x37")).toBeNull();
  });
});

describe("Etiquetas de artículos", () => {
  const abrir = async () => {
    const onCerrar = vi.fn();
    render(<EtiquetasArticulos ids={["z", "t"]} onCerrar={onCerrar} />);
    await screen.findByRole("table", { name: "Artículos a etiquetar" });
    return onCerrar;
  };
  const ultima = () => post.mock.calls.filter(([r]) => r === "/productos/etiquetas/muestra").slice(-1)[0][1];

  it("enseña la primera, cuántas salen y lo que no va a salir como se espera", async () => {
    await abrir();
    expect(await screen.findByAltText("Vista previa de la primera etiqueta")).toHaveAttribute("src", "data:image/png;base64,AAAA");
    expect(screen.getByText("2 etiquetas")).toBeInTheDocument();
    expect(screen.getByText(/lleva su código de artículo en barras: Tornillo/)).toBeInTheDocument();
    expect(screen.getByLabelText("Lote de Zumo de naranja")).toBeInTheDocument();
  });

  it("imprime cuántas se quieren de cada unidad, con su lote, y recuerda cómo se han impreso", async () => {
    const onCerrar = await abrir();
    fireEvent.change(screen.getByLabelText("Unidad a etiquetar de Zumo de naranja"), { target: { value: "caja" } });
    fireEvent.change(screen.getByLabelText("Lote de Zumo de naranja"), { target: { value: "L25" } });
    fireEvent.click(screen.getByRole("button", { name: "Según existencias" }));
    fireEvent.change(await screen.findByLabelText("Hoja o rollo"), { target: { value: "rollo-58x40" } });
    fireEvent.change(screen.getByLabelText("Precio"), { target: { value: "Ninguno" } });
    fireEvent.click(screen.getByRole("button", { name: "Imprimir etiquetas" }));

    await waitFor(() => expect(onCerrar).toHaveBeenCalled());
    const [ruta, cuerpo] = archivo.mock.calls[0];
    expect(ruta).toBe("/productos/etiquetas/pdf");
    // Del tornillo no hay existencias: no lleva ninguna.
    expect(cuerpo.lineas).toEqual([{ productoId: "z", unidad: "caja", copias: 2, lote: "L25", caducidad: null }]);
    expect(cuerpo.opciones).toMatchObject({ formato: "rollo-58x40", precio: "Ninguno", tarifaId: null });
    expect(opcionesRecordadas()).toMatchObject({ formato: "rollo-58x40", precio: "Ninguno", posicion: 1 });
  });

  it("aprovecha una hoja empezada y admite un rollo de otra medida, que no tiene posición", async () => {
    await abrir();
    fireEvent.click(await screen.findByRole("button", { name: "Empezar en la posición 5" }));
    await waitFor(() => expect(ultima().opciones).toMatchObject({ formato: "70x37", posicion: 5 }));
    fireEvent.change(screen.getByLabelText("Hoja o rollo"), { target: { value: "medida" } });
    fireEvent.change(screen.getByLabelText("Ancho en mm"), { target: { value: "62,5" } });
    await waitFor(() => expect(ultima().opciones.formato).toBe("rollo-62.5x40"));
    expect(screen.queryByRole("button", { name: "Empezar en la posición 5" })).toBeNull();
  });

  it("sin ninguna etiqueta no imprime, y dice por qué no se puede", async () => {
    await abrir();
    fireEvent.click(screen.getByRole("button", { name: "Quitar Tornillo" }));
    fireEvent.change(screen.getByLabelText("Etiquetas de Zumo de naranja"), { target: { value: "0" } });
    fireEvent.click(screen.getByRole("button", { name: "Imprimir etiquetas" }));
    expect(await screen.findByText("Indica el número de etiquetas de algún artículo.")).toBeInTheDocument();
    expect(archivo).not.toHaveBeenCalled();

    post.mockRejectedValue(new Error("Ese formato de etiquetas no existe."));
    fireEvent.change(screen.getByLabelText("Etiquetas de Zumo de naranja"), { target: { value: "1" } });
    expect(await screen.findByText("Ese formato de etiquetas no existe.")).toBeInTheDocument();
  });
});

describe("Códigos de barras", () => {
  const fila = (cambio: object) => ({ productoId: "z", referencia: "ZUMO", articulo: "Zumo de naranja", activo: true, familia: null, marca: null, unidad: "ud", unidadBase: "ud", factor: 1, codigo: "8410000000016", tipo: "Ean13", principal: true, revisar: false, ...cambio });
  const DATOS = {
    dia: "2026-12-23",
    codigos: [fila({}), fila({ codigo: "8410000000023", principal: false }), fila({ unidad: "caja", factor: 12, codigo: "18410000000013", tipo: "Dun14", principal: false }), fila({ productoId: "t", referencia: "TOR", articulo: "Tornillo", codigo: null, tipo: null, principal: false })],
    resumen: { articulos: 2, codigos: 3, sinCodigo: 1, cajas: 1, cajasSinCodigo: 0, propios: 0, revisar: 0 },
  };
  const abrir = async () => {
    get.mockImplementation((ruta: string) => Promise.resolve(ruta.startsWith("/informes/codigos-barras") ? DATOS : ruta.endsWith("/formatos") ? FORMATOS : []));
    render(<MemoryRouter><CodigosBarras /></MemoryRouter>);
    await screen.findByText("18410000000013");
  };

  it("dice cuántos hay de cada clase y filtra en el servidor", async () => {
    await abrir();
    const situacion = screen.getByRole("group", { name: "Situación" });
    expect(within(situacion).getByRole("button", { name: /Todos/ })).toHaveTextContent("Todos 4");
    expect(screen.getByText("Sin código")).toBeInTheDocument();
    expect(screen.getByText("caja de 12 ud")).toBeInTheDocument();
    fireEvent.click(within(situacion).getByRole("button", { name: /Artículos sin código/ }));
    await waitFor(() => expect(get).toHaveBeenCalledWith("/informes/codigos-barras?situacion=SinCodigo"));
  });

  it("de los elegidos se imprimen etiquetas: una por unidad aunque tenga dos códigos", async () => {
    await abrir();
    fireEvent.click(screen.getByLabelText("Seleccionar todos"));
    fireEvent.click(screen.getByRole("button", { name: "Imprimir etiquetas" }));
    const dialogo = await screen.findByRole("dialog", { name: "Etiquetas de artículos" });
    expect(await within(dialogo).findAllByLabelText(/^Etiquetas de /)).toHaveLength(3);
    expect(post).toHaveBeenCalledWith("/productos/etiquetas/articulos", { seleccion: { ids: ["z", "t"] } });
  });
});

describe("Catálogo con fotos", () => {
  const abrir = (cambio = {}) => {
    const props = { consulta: "?tarifa=1&agrupar=Familia", archivo: "catalogo.pdf", emails: () => Promise.resolve(["ana@ejemplo.es"]), envia: true, agrupado: true, onEnviado: vi.fn(), onCerrar: vi.fn(), ...cambio };
    render(<CatalogoArticulos {...props} />);
    return props;
  };

  it("se imprime con los filtros de la lista y lo que se quiere enseñar", async () => {
    const { onCerrar } = abrir();
    fireEvent.click(screen.getByRole("button", { name: "Tres" }));
    fireEvent.click(screen.getByLabelText("Precio"));
    fireEvent.change(screen.getByLabelText("Título"), { target: { value: "Primavera" } });
    fireEvent.click(screen.getByRole("button", { name: "Imprimir catálogo" }));
    await waitFor(() => expect(onCerrar).toHaveBeenCalled());
    const p = new URLSearchParams((archivo.mock.calls[0][0] as string).split("?")[1]);
    expect(Object.fromEntries(p)).toMatchObject({ tarifa: "1", agrupar: "Familia", formato: "TresColumnas", precios: "false", codigo: "true", portada: "true", titulo: "Primavera" });
  });

  it("se manda por correo al cliente de la lista", async () => {
    const { onEnviado } = abrir();
    fireEvent.click(screen.getByRole("button", { name: "Enviarlo por correo" }));
    expect(await screen.findByLabelText("Para")).toHaveValue("ana@ejemplo.es");
    fireEvent.click(screen.getByRole("button", { name: "Enviar" }));
    await waitFor(() => expect(onEnviado).toHaveBeenCalledWith("ana@ejemplo.es"));
    expect(post.mock.calls[0][0]).toMatch(/^\/informes\/precios-venta\/catalogo\/correo\?tarifa=1/);
  });

  it("sin agrupar por familia, no ofrece una página para cada una", () => {
    abrir({ agrupado: false, envia: false });
    expect(screen.queryByLabelText("Cada familia en página nueva")).toBeNull();
    expect(screen.queryByRole("button", { name: "Enviarlo por correo" })).toBeNull();
    expect(consultaCatalogo("?iva=con", { titulo: " " } as never)).toBe("?iva=con");
  });
});

describe("Selector de varios", () => {
  it("añade los que faltan y quita los puestos", () => {
    const onCambio = vi.fn();
    render(<SelectorVarios id="v" valores={["a"]} opciones={[{ id: "a", nombre: "Tienda" }, { id: "b", nombre: "Obra" }, { id: "c", nombre: "Antigua", activo: false }]} onCambio={onCambio} anadir="Añadir otra" />);
    expect(screen.getAllByRole("option").map((o) => o.textContent)).toEqual(["Añadir otra", "Obra"]);
    fireEvent.change(screen.getByRole("combobox"), { target: { value: "b" } });
    expect(onCambio).toHaveBeenLastCalledWith(["a", "b"]);
    fireEvent.click(screen.getByRole("button", { name: "Quitar Tienda" }));
    expect(onCambio).toHaveBeenLastCalledWith([]);
  });
});
