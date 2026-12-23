import { afterEach, describe, expect, it, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { ProveedorToast } from "../lib/toast";
import { reposicion, situacionNivel } from "../lib/reposicion.fixture";
import { NivelesDeStock } from "./NivelesDeStock";
import { Reposicion } from "./Reposicion";

vi.mock("../lib/cliente", () => ({ api: { get: vi.fn(), post: vi.fn(), archivo: vi.fn() } }));
const get = api.get as unknown as ReturnType<typeof vi.fn>;
const post = api.post as unknown as ReturnType<typeof vi.fn>;
const archivo = api.archivo as unknown as ReturnType<typeof vi.fn>;

afterEach(() => { cleanup(); vi.restoreAllMocks(); get.mockReset(); post.mockReset(); archivo.mockReset(); });

const montar = (C: () => JSX.Element, datos: Record<string, unknown>, sinPermiso: string[] = []) => {
  vi.spyOn(sesion, "tienePermiso").mockImplementation((p) => !sinPermiso.includes(p));
  get.mockImplementation((r: string) => Promise.resolve(datos[r] ?? []));
  return render(<MemoryRouter><ProveedorToast><C /></ProveedorToast></MemoryRouter>);
};

const oferta = { proveedorId: "v1", nombre: "Mayorista SL", habitual: true, referencia: null, unidad: "caja", factor: 6, cantidad: 4, precio: 12, deFicha: false, plazoEntregaDias: 3 };
const TIENDA = reposicion({
  almacenId: "tienda", almacenNombre: "Tienda", motivo: "BajoMinimo", fisico: 5, previsto: 5, minimo: 18, umbral: 18, cantidad: 42, reponer: "Traspaso", almacenOrigenId: "general", cantidadTraspaso: 40,
  otrosAlmacenes: [{ almacenId: "general", nombre: "General", libre: 40 }, { almacenId: "nave", nombre: "Nave", libre: 7 }], almacenFabricacionId: "tienda", almacenEntregaId: "tienda", almacenEntregaNombre: "Tienda",
});
const GENERAL = reposicion({
  almacenId: "general", almacenNombre: "General", motivo: "ParaTraspasar", fisico: 40, paraTraspasar: 42, previsto: -2, cantidad: 24, proveedorId: "v1", proveedorHabitualId: "v1", proveedorNombre: "Mayorista SL",
  unidadCompra: "caja", factorCompra: 6, cantidadCompra: 4, precioUnidadCompra: 12, almacenEntregaId: "general", almacenEntregaNombre: "General", ofertas: [oferta],
});

describe("Reposición", () => {
  it("separa lo que se compra de lo que se trae de otro almacén, y hace cada cosa con su botón", async () => {
    const agua = { ...TIENDA, productoId: "a2", nombre: "Agua", cantidadTraspaso: 6, cantidad: 6, porPedir: 6 };
    const motivos = [{ id: "m0", codigo: "TRASPASO", activo: true, paraTraspasos: true }, { id: "m1", codigo: "REPONER", activo: true, paraTraspasos: true }];
    montar(Reposicion, { "/compras/reposicion": [GENERAL, TIENDA, agua], "/inventario/motivos": motivos });
    expect(await screen.findByText("Faltan 2 botellas para los otros almacenes")).toBeInTheDocument();
    expect(screen.getAllByText("Quedarán 5 y el mínimo es 18")).toHaveLength(2);
    expect(screen.getByText(/No hay más libre: faltarán 2 botellas/)).toBeInTheDocument();
    expect(within(screen.getByLabelText("Pedidos que se crearán")).getByText("Para General")).toBeInTheDocument();

    // Los dos artículos van en el mismo viaje: un traspaso en borrador, que se envía al cargarlo.
    post.mockResolvedValue({ id: "t1", almacen: "General", almacenDestino: "Tienda" });
    fireEvent.click(screen.getByText("Preparar el traspaso"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/documentos", {
      tipo: "Traspaso", almacenId: "general", almacenDestinoId: "tienda", recepcionAparte: true, motivoId: "m1",
      lineas: [{ productoId: "a1", cantidad: 40, exacta: false }, { productoId: "a2", cantidad: 6, exacta: false }],
    }));
    expect(post).toHaveBeenCalledTimes(1);
    expect(await screen.findByRole("link", { name: "De General a Tienda" })).toHaveAttribute("href", "/traspasos/t1");

    post.mockResolvedValue({ pedidos: [{ id: "pc1", numeroCompleto: "PC2026/000001" }], errores: [] });
    await waitFor(() => expect(screen.getByText("Crear pedido")).toBeEnabled());
    fireEvent.click(screen.getByText("Crear pedido"));
    await waitFor(() => expect(post).toHaveBeenLastCalledWith("/compras/reposicion/generar", { criterio: "Habitual", encargos: [{ productoId: "a1", almacenId: "general", proveedorId: "v1", cantidad: 4 }] }));
  });

  it("se puede traer de otro almacén y no pasa de lo que tiene libre", async () => {
    montar(Reposicion, { "/compras/reposicion": [TIENDA] });
    fireEvent.change(await screen.findByLabelText("Cómo se repone Zumo en Tienda"), { target: { value: "traspaso:nave" } });
    expect(screen.getByLabelText("Cantidad de Zumo en Tienda")).toHaveValue(7);
    expect(screen.getByText(/faltarán 35 botellas/)).toBeInTheDocument();
    expect(screen.getByText("Crear pedido")).toBeDisabled();
  });

  it("lo que viene de otro almacén está en camino, y lo que ya cubre un traspaso en borrador no se marca", async () => {
    montar(Reposicion, { "/compras/reposicion": [{ ...TIENDA, enTraspaso: 12, cantidad: 30, traspasoEnBorrador: 30 }] });
    expect(await screen.findByText("12 de otro almacén")).toBeInTheDocument();
    expect(screen.getByText("y 30 en traspasos en borrador")).toBeInTheDocument();
    expect(screen.getByLabelText("Reponer Zumo en Tienda")).not.toBeChecked();
  });

  it("no marca lo que ya cubre un pedido en borrador ni lo que no se sabe cómo reponer", async () => {
    montar(Reposicion, { "/compras/reposicion": [{ ...GENERAL, enBorrador: 24 }, { ...TIENDA, cantidadTraspaso: 0, otrosAlmacenes: [] }] });
    expect(await screen.findByLabelText("Reponer Zumo en General")).not.toBeChecked();
    expect(screen.getByText("y 24 en pedidos en borrador")).toBeInTheDocument();
    expect(screen.getByLabelText("Reponer Zumo en Tienda")).toBeDisabled();
    expect(screen.getByText("Se trae de otro almacén, que hoy no tiene.")).toBeInTheDocument();
    expect(screen.getByText("Crear pedido")).toBeDisabled();
  });

  it("propone fabricar lo que tiene escandallo y no se compra, y filtra por el motivo", async () => {
    const mesa = reposicion({ productoId: "m1", nombre: "Mesa", unidad: "ud", motivo: "PuntoPedido", previsto: 1, umbral: 2, cantidad: 6, sePuedeFabricar: true, almacenFabricacionId: "taller" });
    montar(Reposicion, { "/compras/reposicion": [GENERAL, mesa] });
    expect(await screen.findByText("Quedarán 1 y se repone con 2")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Por sus niveles 1" }));
    expect(screen.queryByText("Zumo")).not.toBeInTheDocument();
    expect(screen.getByText("Crear pedido")).toBeDisabled();
    post.mockResolvedValue({});
    fireEvent.click(screen.getByText("Crear la orden de fabricación"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/produccion/ordenes", { productoId: "m1", cantidad: 6, almacenId: "taller" }));
  });

  it("quien no puede traspasar ni fabricar solo ve cómo comprar, y dice lo que ha fallado", async () => {
    montar(Reposicion, { "/compras/reposicion": [{ ...TIENDA, sePuedeFabricar: true, ofertas: [oferta] }] }, ["inventario.gestionar", "produccion.gestionar"]);
    const como = await screen.findByLabelText("Cómo se repone Zumo en Tienda");
    expect([...como.querySelectorAll("option")].map((o) => o.value)).toEqual(["", "compra:v1"]);
    fireEvent.change(como, { target: { value: "compra:v1" } });
    post.mockRejectedValue(new Error("Mayorista SL está bloqueado."));
    fireEvent.click(screen.getByText("Crear pedido"));
    expect(await screen.findByText("Mayorista SL está bloqueado.")).toBeInTheDocument();
  });
});

describe("Niveles de stock", () => {
  const NIVELES = [
    situacionNivel({ almacenId: "tienda", almacenNombre: "Tienda", estado: "BajoMinimo", fisico: 5, previsto: 5, minimo: 18, maximo: 48, falta: 42, seTraeDe: "General" }),
    situacionNivel({ almacenId: "general", almacenNombre: "General", estado: "SobreMaximo", fisico: 300, previsto: 300, maximo: 240, exceso: 60, valorExceso: 72.6 }),
    situacionNivel({ productoId: "a2", nombre: "Agua", familia: null, fisico: 50, previsto: 50, minimo: 20 }),
  ];

  it("cuenta cada situación, se filtra y se imprime lo que se ve", async () => {
    montar(NivelesDeStock, { "/compras/reposicion/niveles": NIVELES });
    fireEvent.click(await screen.findByRole("button", { name: "Sobre máximo 1" }));
    expect(screen.queryByText("Tienda")).not.toBeInTheDocument();
    expect(screen.getAllByText(/72,60/).length).toBe(2);

    archivo.mockResolvedValue(new Blob());
    URL.createObjectURL = vi.fn(() => "blob:x");
    URL.revokeObjectURL = vi.fn();
    fireEvent.click(screen.getByText("Imprimir PDF"));
    await waitFor(() => expect(archivo).toHaveBeenCalled());
    const [ruta, informe] = archivo.mock.calls[0];
    expect(ruta).toBe("/informes/pdf");
    expect([informe.titulo, informe.subtitulo]).toEqual(["Niveles de stock", "Sobre máximo"]);
    expect(informe.filas).toHaveLength(1);
    expect(informe.filas[0].slice(0, 5)).toEqual(["Zumo ZUM-1", "Bebidas", "General", "300 botellas", "300"]);
    expect(informe.totales[informe.totales.length - 1]).toMatch(/72,60/);
  });

  it("dice dónde se ponen si no hay ninguno", async () => {
    montar(NivelesDeStock, {});
    expect(await screen.findByText(/Se ponen en su ficha, en la pestaña Almacén/)).toBeInTheDocument();
  });
});
