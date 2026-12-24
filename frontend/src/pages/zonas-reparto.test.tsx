import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { ZonasReparto } from "./ZonasReparto";
import { cuerpoZona, diasCortos, formularioZonaDe, formularioZonaVacio, proximoTexto, type Zona } from "../lib/zonas";

// T7c1: zonas y rutas de reparto (días, transportista, instrucciones, clientes de la zona, borrado solo sin uso).

const NORTE: Zona = {
  id: "z1", nombre: "Ruta Huerta Norte", codigo: "R1", diasReparto: [1, 3, 5], diasTexto: "lunes, miércoles y viernes", orden: 1,
  transportistaId: "t1", transportista: "Transportes del Turia", observaciones: "Salida a las 7:30", activa: true, proximoReparto: "2026-12-21",
  clientes: 2, direcciones: 1,
};
const LIBRE: Zona = {
  ...NORTE, id: "z2", nombre: "Recogida en almacén", codigo: "REC", diasReparto: [], diasTexto: "", orden: 9, transportistaId: null, transportista: null,
  observaciones: null, proximoReparto: null, clientes: 0, direcciones: 0,
};
const CERRADA: Zona = { ...LIBRE, id: "z3", nombre: "Ruta antigua", codigo: null, activa: false };

const CLIENTES_NORTE = [
  { clienteId: "c1", codigo: "10", nombre: "Bar El Puerto", activo: true, porFicha: true, direccionId: null, direccionNombre: null,
    direccion: "Paseo Marítimo 3", poblacion: "46011 Valencia", contacto: null, telefono: "963 11 22 33", observaciones: null },
  { clienteId: "c2", codigo: "11", nombre: "Almacenes Xàtiva SL", activo: false, porFicha: false, direccionId: "d1", direccionNombre: "Nave 3",
    direccion: "Pol. El Pla, nave 3", poblacion: "46800 Xàtiva", contacto: "Jefe de almacén", telefono: "962 00 01 11", observaciones: "Descarga de 8 a 13 h" },
];

function respuesta(ruta: string) {
  if (ruta === "/zonas-reparto") return Promise.resolve([NORTE, LIBRE, CERRADA]);
  if (ruta === "/zonas-reparto/z1") return Promise.resolve(NORTE);
  if (ruta === "/zonas-reparto/z1/clientes") return Promise.resolve(CLIENTES_NORTE);
  if (ruta === "/transportistas") return Promise.resolve([{ id: "t1", nombre: "Transportes del Turia", activo: true }, { id: "t2", nombre: "Agencia Sur", activo: true }]);
  return Promise.resolve([]);
}

const montar = () => render(<ProveedorToast><ZonasReparto /></ProveedorToast>);
const pestana = (nombre: string) => screen.getByRole("tab", { name: new RegExp(`^${nombre}`) });

async function abrir(nombre: string) {
  montar();
  fireEvent.click(await screen.findByText(nombre));
  return screen.findByRole("heading", { name: nombre });
}

describe("Zona de reparto: lógica", () => {
  it("días cortos, próximo reparto con su día y cuerpo con los días ordenados", () => {
    expect(diasCortos([5, 1, 3])).toBe("L · X · V");
    expect(diasCortos([])).toBe("");
    expect(proximoTexto("2026-12-27")).toBe("domingo 27/12/2026");
    const c = cuerpoZona({ ...formularioZonaDe(NORTE), dias: [5, 1], codigo: " r2 ", observaciones: "  " });
    expect(c).toEqual({ nombre: "Ruta Huerta Norte", codigo: "r2", diasReparto: [1, 5], orden: 1, transportistaId: "t1", observaciones: null, activa: true });
  });

  it("rechaza una zona sin nombre o con un orden que no es un entero desde 0", () => {
    expect(() => cuerpoZona(formularioZonaVacio())).toThrow("necesita un nombre");
    expect(() => cuerpoZona({ ...formularioZonaVacio(), nombre: "X", orden: "-1" })).toThrow("entero desde 0");
    expect(() => cuerpoZona({ ...formularioZonaVacio(), nombre: "X", orden: "1,5" })).toThrow("entero desde 0");
  });
});

describe("Zonas de reparto: lista y ficha", () => {
  beforeEach(() => {
    get.mockReset(); post.mockReset(); put.mockReset(); del.mockReset();
    get.mockImplementation(respuesta);
  });

  it("la lista muestra días, próximo reparto, transportista y uso; las desactivadas, a petición", async () => {
    montar();
    const fila = (await screen.findByText("Ruta Huerta Norte")).closest("tr")!;
    expect(within(fila).getByText("L · X · V")).toHaveAttribute("title", "lunes, miércoles y viernes");
    expect(within(fila).getByText("lunes 21/12/2026")).toBeInTheDocument();
    expect(within(fila).getByText("Transportes del Turia")).toBeInTheDocument();
    expect(within(screen.getByText("Recogida en almacén").closest("tr")!).getByText("Sin días fijos")).toBeInTheDocument();
    expect(screen.queryByText("Ruta antigua")).not.toBeInTheDocument();

    fireEvent.click(screen.getByRole("button", { name: /Incluir desactivadas/ }));
    expect(screen.getByText("Ruta antigua")).toBeInTheDocument();
    expect(screen.getByText("Desactivada")).toBeInTheDocument();
  });

  it("la ficha guarda los días marcados, el transportista y las instrucciones", async () => {
    put.mockResolvedValue(NORTE);
    await abrir("Ruta Huerta Norte");
    expect(screen.getByText("· Próximo reparto el lunes 21/12/2026")).toBeInTheDocument();
    const lunes = screen.getByRole("button", { name: "Lunes" });
    expect(lunes).toHaveAttribute("aria-pressed", "true");
    fireEvent.click(lunes);
    fireEvent.click(screen.getByRole("button", { name: "Sábado" }));
    expect(screen.getByRole("button", { name: "Sábado" })).toHaveAttribute("aria-pressed", "true");
    fireEvent.change(await screen.findByLabelText("Transportista de la ruta"), { target: { value: "t2" } });
    fireEvent.click(pestana("Instrucciones"));
    fireEvent.change(screen.getByLabelText("Instrucciones de reparto"), { target: { value: "Llamar la víspera" } });

    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));

    await waitFor(() => expect(put).toHaveBeenCalled());
    const [ruta, cuerpo] = put.mock.calls[0];
    expect(ruta).toBe("/zonas-reparto/z1");
    expect(cuerpo).toMatchObject({ diasReparto: [3, 5, 6], transportistaId: "t2", observaciones: "Llamar la víspera", activa: true });
  });

  it("alta de una zona nueva", async () => {
    post.mockResolvedValue({ ...LIBRE, id: "z9", nombre: "Ruta Costa" });
    montar();
    fireEvent.click(await screen.findByRole("button", { name: "+ Nueva zona" }));
    expect(screen.queryByRole("tab", { name: /^Clientes/ })).not.toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Nombre de la zona o ruta"), { target: { value: "Ruta Costa" } });
    fireEvent.click(screen.getByRole("button", { name: "Martes" }));

    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));

    await waitFor(() => expect(post).toHaveBeenCalledWith("/zonas-reparto", expect.objectContaining({ nombre: "Ruta Costa", diasReparto: [2], transportistaId: null })));
  });

  it("la pestaña Clientes lista los de la ficha y las direcciones de envío de la zona", async () => {
    await abrir("Ruta Huerta Norte");
    fireEvent.click(pestana("Clientes"));
    const tabla = await screen.findByRole("table", { name: "Clientes de la zona" });
    const filas = within(tabla).getAllByRole("row").slice(1);
    expect(within(filas[0]).getByText("Ficha del artículo")).toBeInTheDocument();
    expect(within(filas[0]).getByText("Paseo Marítimo 3, 46011 Valencia")).toBeInTheDocument();
    expect(within(filas[1]).getByText("Envío «Nave 3»")).toBeInTheDocument();
    expect(within(filas[1]).getByText("Jefe de almacén · 962 00 01 11")).toBeInTheDocument();
    expect(within(filas[1]).getByText("Descarga de 8 a 13 h")).toBeInTheDocument();
    expect(within(filas[1]).getByText("De baja")).toBeInTheDocument();
  });

  it("una zona en uso no se elimina: explica por qué y propone desactivarla", async () => {
    await abrir("Ruta Huerta Norte");
    fireEvent.click(screen.getByRole("button", { name: "Eliminar" }));
    const dialogo = await screen.findByRole("alertdialog");
    expect(dialogo).toHaveTextContent("Está en uso: 2 clientes por su ficha y 1 dirección de envío. Desactívala");
    expect(within(dialogo).queryByRole("button", { name: "Eliminar" })).not.toBeInTheDocument();
    expect(del).not.toHaveBeenCalled();
  });

  it("desactivar guarda la zona tal como estaba, solo con activa = false", async () => {
    put.mockResolvedValue({ ...NORTE, activa: false });
    await abrir("Ruta Huerta Norte");
    fireEvent.click(screen.getByRole("button", { name: "Sábado" }));
    fireEvent.click(screen.getByRole("button", { name: "Desactivar" }));
    const dialogo = await screen.findByRole("alertdialog");
    expect(dialogo).toHaveTextContent("2 clientes por su ficha y 1 dirección de envío la conservan");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Desactivar" }));

    await waitFor(() => expect(put).toHaveBeenCalled());
    expect(put.mock.calls[0][1]).toMatchObject({ diasReparto: [1, 3, 5], activa: false });
    expect(await screen.findByText("Desactivada")).toBeInTheDocument();
  });

  it("una zona sin uso se elimina tras confirmar", async () => {
    get.mockImplementation((ruta: string) => (ruta === "/zonas-reparto/z2" ? Promise.resolve(LIBRE) : respuesta(ruta)));
    del.mockResolvedValue(undefined);
    await abrir("Recogida en almacén");
    fireEvent.click(screen.getByRole("button", { name: "Eliminar" }));
    const dialogo = await screen.findByRole("alertdialog");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Eliminar" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/zonas-reparto/z2"));
  });
});
