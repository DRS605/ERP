// AL5: las reservas (lista, cambio, entrega, varias a la vez) y las existencias de la empresa en sus tres vistas.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del: vi.fn() } }));
const descargar = vi.hoisted(() => vi.fn(() => Promise.resolve()));
vi.mock("../lib/listadoTerceros", async (original) => ({ ...(await original<object>()), descargarListado: descargar }));
const sin = vi.hoisted(() => ({ permisos: [] as string[] }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => !sin.permisos.includes(p), token: "t", usuario: null, empresa: null } }));

import { masDias, hoyIso } from "../lib/hoy";
import { existenciasDePrueba, renglonDePrueba, reservaDePrueba } from "../lib/reservas.fixture";
import { Reservas } from "./Reservas";
import { Stock } from "./Stock";

const ALMACENES = [{ id: "a1", codigo: "CEN", nombre: "Central", activo: true, esPrincipal: true }, { id: "a2", codigo: "TIE", nombre: "Tienda", activo: true }];
const hueco = (lote: string | null, cantidad: number, apartado = 0, estado = "Servible") => ({ ubicacionId: null, ubicacion: null, lote, caducidad: null, entrada: null, cantidad, apartado, estado });
const DISPONIBLE = {
  fisicoTotal: 60, reservadoTotal: 22, disponibleTotal: 28,
  porAlmacen: [{ almacenId: "a1", almacenNombre: "Central", fisico: 60, reservado: 22, disponible: 28, noServible: 10, huecos: [hueco("N-1", 30, 12), hueco("N-2", 20), hueco("N-0", 10, 0, "Caducado")] }],
};
const DE_PEDIDO = reservaDePrueba({ id: "r2", origenTipo: "PedidoVenta", referencia: "PV2026/7", clienteId: "c1", cliente: "Bar Paco", lote: "N-1", loteId: "l1", cantidad: 12 });
const VENCIDA = reservaDePrueba({ id: "r3", estado: "Vencida", venceEl: "2026-12-10", referencia: "Obra 4", cantidad: 5 });
const CORTA = reservaDePrueba({ id: "r4", referencia: "Muestras", sinCubrir: 4 });
let rutas: Record<string, unknown>;
let lugar: ReturnType<typeof createMemoryRouter>;

function abrir(ruta: string) {
  lugar = createMemoryRouter([{ path: "/reservas", element: <Reservas /> }, { path: "/stock", element: <Stock /> }, { path: "*", element: <p>Otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={lugar} /></ProveedorToast>);
}
const texto = (e: HTMLElement) => (e.textContent ?? "").replace(/\u00a0/g, " ");
const filas = () => screen.getAllByRole("row").slice(1).map((r) => within(r).getAllByRole("cell").map(texto).filter(Boolean).join(" | "));
const opciones = (e: HTMLElement) => within(e).getAllByRole("option").map(texto);
const escribir = (e: HTMLElement, value: string) => fireEvent.change(e, { target: { value } });

beforeEach(() => {
  sin.permisos = [];
  for (const f of [get, post, put, descargar]) f.mockClear();
  rutas = {
    "/inventario/almacenes": ALMACENES, "/inventario/disponibilidad/p1": DISPONIBLE, "/inventario/reservas": { reservas: [reservaDePrueba(), DE_PEDIDO, VENCIDA, CORTA], hayMas: false },
    "/inventario/motivos": [
      { id: "m1", codigo: "MUESTRA", nombre: "Muestra", clase: "Muestra", paraEntradas: false, paraSalidas: true, activo: true }, { id: "m9", codigo: "OTRO", nombre: "Otro motivo", clase: "General", paraEntradas: true, paraSalidas: true, activo: true },
    ],
    "/clientes/buscar": { elementos: [{ id: "c9", codigo: "C009", nombre: "Hotel Mar" }] }, "/productos/buscar": { elementos: [{ id: "p1", referencia: "NAR", nombre: "Naranja", unidad: "kg" }] },
  };
  get.mockImplementation((r: string) => Promise.resolve(rutas[r.split("?")[0]] ?? []));
  post.mockResolvedValue({});
  put.mockResolvedValue(null);
});

describe("Reservas", () => {
  it("dice de dónde es cada una, para quién y si sigue teniendo mercancía, y solo entrega las hechas a mano", async () => {
    abrir("/reservas");
    await screen.findByText("Feria");
    expect(filas()).toEqual([
      "20/12/2026Ana | NaranjaNAR | Central | Feria | 10 kg | Vigente | CambiarEntregarLiberar",
      "20/12/2026Ana | NaranjaNAR | CentralLote N-1 | PV2026/7Bar Paco | 12 kg | Vigente | CambiarLiberar",
      "20/12/2026Ana | NaranjaNAR | Central | Obra 4 | 5 kg | VencidaDesde el 10/12/2026 | CambiarLiberar",
      "20/12/2026Ana | NaranjaNAR | Central | Muestras | 10 kg | Faltan 4 | CambiarEntregarLiberar",
    ]);
    expect(get).toHaveBeenCalledWith("/inventario/reservas?estado=Pendiente");

    // Lo elegido va en la dirección, y lo que se descarga es lo que se ve.
    escribir(screen.getByLabelText("Estado"), "Servida");
    escribir(screen.getByLabelText("Para qué son"), "true");
    await waitFor(() => expect(get).toHaveBeenLastCalledWith("/inventario/reservas?estado=Servida&dePedido=true"));
    expect(lugar.state.location.search).toBe("?estado=Servida&dePedido=true");
    fireEvent.click(screen.getByRole("button", { name: "PDF" }));
    expect(descargar).toHaveBeenCalledWith("/inventario/reservas/lista.pdf?estado=Servida&dePedido=true", "reservas.pdf");
  });

  it("a la de un pedido se le da un lote, y lo que se le quita sigue reservado", async () => {
    abrir("/reservas?texto=PV2026");
    fireEvent.click(await screen.findByText("PV2026/7"));
    const d = within(await screen.findByRole("dialog", { name: "Cambiar la reserva · Naranja" }));
    // El suyo cuenta como libre para ella; lo caducado no se ofrece. Lo demás del pedido no se toca.
    await waitFor(() => expect(opciones(d.getByLabelText("De dónde"))).toEqual(["De lo que haya", "lote N-1: 30 kg, 12 en reservas", "lote N-2: 20 kg"]));
    expect(texto(d.getByText(/^Se pueden/))).toBe("Se pueden reservar 30 kg.");
    expect(d.queryByLabelText("Cliente")).toBeNull();
    escribir(d.getByLabelText("De dónde"), "|N-2");
    expect(texto(d.getByText(/^Se pueden/))).toBe("Se pueden reservar 20 kg.");
    escribir(d.getByLabelText("Cantidad (kg)"), "8");
    expect(d.getByLabelText("Los otros 4 kg siguen en reserva donde estaban")).toBeChecked();
    fireEvent.click(d.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/inventario/reservas/r2", {
      almacenId: "a1", ubicacionId: null, lote: "N-2", cantidad: 8, venceEl: null, referencia: "PV2026/7", clienteId: "c1", observaciones: null, dejarResto: true,
    }));
    expect(await screen.findByText("Reserva cambiada.")).toBeInTheDocument();
  });

  it("se reserva a mano con su artículo, su cliente y hasta un día", async () => {
    post.mockResolvedValue({ id: "nueva" });
    abrir("/reservas");
    await screen.findByText("Feria");
    await waitFor(() => expect(screen.getByRole("button", { name: "+ Nueva reserva" })).toBeEnabled());
    fireEvent.click(screen.getByRole("button", { name: "+ Nueva reserva" }));
    const d = within(await screen.findByRole("dialog", { name: "Nueva reserva" }));
    fireEvent.click(d.getByRole("button", { name: "Reservar" }));
    expect(await d.findByText("Elige un artículo.")).toBeInTheDocument();
    escribir(d.getByLabelText("Artículo"), "nar");
    fireEvent.mouseDown(await d.findByText("Naranja"));
    await waitFor(() => expect(texto(d.getByText(/^Se pueden/))).toBe("Se pueden reservar 28 kg."));
    escribir(d.getByLabelText("Cantidad (kg)"), "6");
    escribir(d.getByLabelText("Hasta el día"), masDias(hoyIso(), 5));
    escribir(d.getByLabelText("Para qué es"), " Boda ");
    escribir(d.getByLabelText("Cliente"), "hotel");
    fireEvent.mouseDown(await d.findByText("Hotel Mar"));
    fireEvent.click(d.getByRole("button", { name: "Reservar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/reservas", {
      productoId: "p1", almacenId: "a1", ubicacionId: null, lote: null, cantidad: 6, venceEl: masDias(hoyIso(), 5), referencia: "Boda", clienteId: "c9", observaciones: null,
    }));
    expect(texto(await screen.findByText(/^Reservado/))).toBe("Reservado: 6 kg de Naranja.");
  });

  it("se entrega en parte con su salida de almacén", async () => {
    post.mockResolvedValue({ id: "d1", numero: "SAL2026/000004" });
    abrir("/reservas");
    fireEvent.click(await screen.findByRole("button", { name: "Entregar Naranja para Feria" }));
    const d = within(await screen.findByRole("dialog", { name: "Entregar · Naranja" }));
    await waitFor(() => expect(d.getByLabelText("Motivo")).toHaveDisplayValue("Otro motivo"));
    escribir(d.getByLabelText("Cantidad (kg)"), "4");
    expect(texto(d.getByText(/^Quedarán/))).toBe("Quedarán 6 kg en reserva.");
    escribir(d.getByLabelText("Motivo"), "m1");
    escribir(d.getByLabelText("Quién se lo lleva"), "Luis");
    fireEvent.click(d.getByRole("button", { name: "Entregar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/reservas/r1/servir", { cantidad: 4, motivoId: "m1", fecha: hoyIso(), persona: "Luis", observaciones: null }));
    expect(await screen.findByText("Entregado con la salida SAL2026/000004.")).toBeInTheDocument();
  });

  it("libera varias de una vez y aparta lo que hay para los pedidos que esperan", async () => {
    abrir("/reservas");
    await screen.findByText("Feria");
    fireEvent.click(screen.getByLabelText("Elegir la de Naranja para Feria"));
    fireEvent.click(screen.getByLabelText("Elegir la de Naranja para PV2026/7"));
    fireEvent.click(within(screen.getByRole("toolbar", { name: "Con las reservas elegidas" })).getByRole("button", { name: "Liberar" }));
    const d = within(await screen.findByRole("alertdialog"));
    expect(d.getByText(/Uno de los pedidos se queda sin mercancía apartada/)).toBeInTheDocument();
    fireEvent.click(d.getByRole("button", { name: "Liberar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/reservas/liberar", { ids: ["r1", "r2"] }));
    expect(await screen.findByText("2 reservas liberadas.")).toBeInTheDocument();

    post.mockResolvedValue({ pedidos: 3 });
    fireEvent.click(screen.getByRole("button", { name: "Reservar a los pedidos que esperan" }));
    expect(await screen.findByText("Se ha reservado mercancía a 3 pedidos.")).toBeInTheDocument();
    expect(post).toHaveBeenLastCalledWith("/inventario/reservas/pedidos");
  });

  it("sin permiso para mover el almacén solo se consultan", async () => {
    sin.permisos = ["inventario.gestionar"];
    abrir("/reservas");
    await screen.findByText("Feria");
    expect(screen.queryByRole("button", { name: "+ Nueva reserva" })).toBeNull();
    expect(screen.queryByRole("button", { name: /^Liberar/ })).toBeNull();
    expect(screen.queryByRole("checkbox")).toBeNull();
  });
});

describe("Existencias de la empresa", () => {
  it("por artículo, con lo reservado, lo que no se sirve y lo que quedará, y lleva a la ficha", async () => {
    rutas["/inventario/existencias"] = existenciasDePrueba([
      renglonDePrueba({ familia: "Cítricos", reservado: 22, noServible: 10, disponible: 68, porServir: 90, porRecibir: 5, previsto: 5 }),
      renglonDePrueba({ productoId: "p2", codigo: "CAJ", articulo: "Caja", unidad: "ud", familia: "Envases", fisico: 12, disponible: 12, porServir: 20, previsto: -8, minimo: 15, coste: 2, valor: 24 }),
    ]);
    abrir("/stock");
    await screen.findByText("Naranja");
    expect(screen.getAllByRole("columnheader").map((c) => texto(c).replace("↕", "")).filter(Boolean)).toEqual(["Artículo", "Hay", "En reservas", "No se sirve", "Disponible", "Por recibir", "Por servir", "Quedará", "Coste", "Valor"]);
    expect(filas().slice(0, 2)).toEqual([
      "NaranjaNAR | 100 kg | 22 | 10 | 68 | 5 | 90 | 5 | 0,50 € | 50,00 € | Reservar", "CajaCAJ | 12 ud | 12 | 20 | −8Mínimo 15 | 2,00 € | 24,00 € | Reservar",
    ]);
    expect(texto(document.querySelector("tfoot") as HTMLElement)).toContain("74,00 €");
    fireEvent.click(screen.getByText("Naranja"));
    await screen.findByText("Otra pantalla");
    expect(lugar.state.location.pathname + lugar.state.location.search).toBe("/productos/p1?pestana=existencias");
  });

  it("por ubicación y lote dice por qué no se sirve, y desde cada línea se reserva justo de ahí", async () => {
    rutas["/inventario/existencias"] = existenciasDePrueba([
      renglonDePrueba({ almacenId: "a1", almacen: "Central", lote: "N-1", loteId: "l1", caducidad: "2027-01-10", estado: "Servible", fisico: 30, reservado: 12, disponible: 18 }),
      renglonDePrueba({ almacenId: "a1", almacen: "Central", lote: "N-0", loteId: "l0", caducidad: "2026-12-01", estado: "Caducado", fisico: 10, disponible: 0 }),
    ], "Sitio");
    abrir("/stock?vista=Sitio&almacenId=a1&cuales=SinDisponible");
    await screen.findByText("N-1");
    expect(get).toHaveBeenCalledWith("/inventario/existencias?detalle=Sitio&cuales=SinDisponible&almacenId=a1");
    expect(filas().slice(0, 2)).toEqual([
      "NaranjaNAR | Central | N-1 | 10/01/2027 | 30 kg | 12 | 18 | 50,00 € | ConsumirReservar", "NaranjaNAR | Central | N-0 | 01/12/2026Caducado | 10 kg | 0 | 50,00 € | Consumir",
    ]);
    fireEvent.click(screen.getByRole("button", { name: "Reservar Naranja" }));
    const d = within(await screen.findByRole("dialog", { name: "Reservar · Naranja" }));
    await waitFor(() => expect(d.getByLabelText("De dónde")).toHaveDisplayValue("lote N-1: 30 kg, 12 en reservas"));
    expect(texto(d.getByText(/^Se pueden/))).toBe("Se pueden reservar 18 kg.");
    escribir(d.getByLabelText("Cantidad (kg)"), "3");
    fireEvent.click(d.getByRole("button", { name: "Reservar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/reservas", expect.objectContaining({ almacenId: "a1", lote: "N-1", cantidad: 3 })));
    fireEvent.click(screen.getByRole("button", { name: "Hoja de cálculo" }));
    expect(descargar).toHaveBeenCalledWith("/inventario/existencias/lista.csv?detalle=Sitio&cuales=SinDisponible&almacenId=a1", "existencias.csv");
  });
});
