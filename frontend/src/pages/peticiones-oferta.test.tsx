import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { beforeEach, describe, expect, it, vi } from "vitest";

const { get, post, put, del, archivo, permisos } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn(), permisos: { solo: null as string[] | null } }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: (p: string) => !permisos.solo || permisos.solo.includes(p), token: "t", usuario: { nombre: "Ana" }, empresa: null } }));

import { enListaDePeticiones, lineaPeticion, ofertaDe, peticionOferta, precioOferta } from "../lib/peticionesOferta.fixture";
import { adjudicadas, alMejorPrecio, costeCon, cuerpoOferta, ofertaEscrita, todoA, totalOfertado, type PeticionOferta } from "../lib/peticionesOferta";
import { lineaPorPedir } from "../lib/solicitudesCompra.fixture";
import { ProveedorToast } from "../lib/toast";
import { PeticionesOferta } from "./PeticionesOferta";

const PAPEL = { id: "p1", referencia: "PA-80", nombre: "Papel A4", unidad: "paquete", unidadCompra: "caja", factorCompra: 5, unidades: [], precioCompra: 4, proveedorHabitualId: null, activo: true, codigoIva: "IVA21" };
const NORTE = { id: "pr4", codigo: "4", nombre: "Cartonajes Norte SL", activo: true, divisa: "USD" };
const NORTE_OF = ofertaDe("o1", "Cartonajes Norte SL", { proveedorId: "pr4", referencia: "Q-77", total: 100, totalEuros: 100, portes: 30, precios: [precioOferta("l1", 6), precioOferta("l2", 4, { diferencia: 33.33 })] });
const SUR_OF = ofertaDe("o2", "Embalajes Sur SL", { precios: [precioOferta("l1", 7, { diferencia: 16.67 }), precioOferta("l2", 3)], total: 100, totalEuros: 100 });
const RESPONDIDA = peticionOferta({
  id: "po2", numero: "PO2026/00002", situacion: "Respondida", asunto: "Embalaje", mejorTotal: 90,
  lineas: [lineaPeticion("l1", "Film", { precioReferencia: 6.5 }), lineaPeticion("l2", "Cartón")],
  ofertas: [NORTE_OF, SUR_OF, ofertaDe("o3", "Cajas Este SL", { estado: "Declinada", motivoDeclinada: "Sin capacidad" })],
});

let rutas: Record<string, unknown>;
const de = (...peticiones: PeticionOferta[]) => ({
  "/compras/peticiones-oferta/lista": { peticiones: peticiones.map(enListaDePeticiones), hayMas: false }, ...Object.fromEntries(peticiones.map((p) => [`/compras/peticiones-oferta/${p.id}`, p])),
});
function montar(ruta: string) {
  const router = createMemoryRouter([{ path: "/peticiones-oferta/:id?", element: <PeticionesOferta /> }, { path: "*", element: <p>Otra pantalla</p> }], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const donde = (router: ReturnType<typeof montar>) => router.state.location.pathname + router.state.location.search;
const pulsar = (nombre: string | RegExp) => fireEvent.click(screen.getByRole("button", { name: nombre }));
const pestana = (nombre: RegExp) => fireEvent.click(screen.getByRole("tab", { name: nombre }));
const escribir = (etiqueta: string, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });
const valor = (etiqueta: string) => (screen.getByLabelText(etiqueta) as HTMLInputElement).value;

beforeEach(() => {
  permisos.solo = null;
  rutas = {
    ...de(peticionOferta(), RESPONDIDA), "/productos/buscar": { elementos: [PAPEL], total: 1 }, "/productos/p1": PAPEL, "/proveedores/pr4": NORTE, "/proveedores/buscar": { elementos: [NORTE] },
    "/compras/precio": { referencia: "", unidad: "caja", factor: 5, precio: 20, descuento: 10, descuento2: 0, precioNeto: 18, origen: "Proveedor", unidadPedido: "caja", cantidadMinima: 0, multiplo: 0 },
  };
  for (const f of [get, post, put, del, archivo]) f.mockReset();
  archivo.mockResolvedValue(new Blob());
  get.mockImplementation((ruta: string) => Promise.resolve(rutas[ruta.split("?")[0]!] ?? []));
});

describe("Cuentas de una petición", () => {
  it("adjudica cada línea al más barato, sin contar las ofertas caducadas ni lo que ya está pedido", () => {
    expect(alMejorPrecio(RESPONDIDA)).toEqual({ l1: { o1: "10" }, l2: { o2: "10" } });
    expect(alMejorPrecio({ ...RESPONDIDA, ofertas: [{ ...NORTE_OF, caducada: true }, SUR_OF] })).toEqual({ l1: { o2: "10" }, l2: { o2: "10" } });
    expect(alMejorPrecio({ ...RESPONDIDA, lineas: [lineaPeticion("l1", "Film", { pendiente: 0 }), lineaPeticion("l2", "Cartón", { pendiente: 4 })] })).toEqual({ l2: { o2: "4" } });
  });

  it("el coste de una oferta completa lleva sus portes en euros; una parcial no se compara", () => {
    expect(costeCon(RESPONDIDA, NORTE_OF)).toBe(130);
    expect(costeCon(RESPONDIDA, { ...NORTE_OF, divisa: "USD", cambio: 1.25 })).toBe(124);
    expect(costeCon(RESPONDIDA, { ...SUR_OF, precios: [precioOferta("l1", 7)] })).toBeNull();
    expect(adjudicadas(RESPONDIDA, todoA(RESPONDIDA, SUR_OF)).map((x) => [x.linea.id, x.cantidad, x.importe])).toEqual([["l1", 10, 70], ["l2", 10, 30]]);
  });

  it("una oferta se manda con lo que tiene precio y con sus dos descuentos", () => {
    const escrita = ofertaEscrita(RESPONDIDA, ofertaDe("o9", "X"), "2026-12-10", "USD");
    escrita.precios[0] = { ...escrita.precios[0]!, precio: "8", descuento: "10+5", cantidadMinima: "50" };
    escrita.portes = "12";
    expect(totalOfertado(escrita, RESPONDIDA.lineas)).toBe(80.4);
    expect(cuerpoOferta(escrita)).toMatchObject({ fecha: "2026-12-10", divisa: "USD", portes: 12, precios: [{ lineaId: "l1", precio: 8, descuento: 10, descuento2: 5, cantidadMinima: 50, plazoDias: null }] });
  });
});

describe("Peticiones de oferta", () => {
  it("la lista dice cuántas respuestas hay y el mejor precio, y se filtra en el servidor", async () => {
    const router = montar("/peticiones-oferta");
    const fila = (await screen.findByText("PO2026/00002")).closest("tr")!;
    expect(within(fila).getByText("Por adjudicar")).toBeInTheDocument();
    expect(within(fila).getByText("3 de 3")).toBeInTheDocument();
    expect(fila).toHaveTextContent("90,00 €");
    fireEvent.change(screen.getByLabelText("Situación"), { target: { value: "Pendientes" } });
    await waitFor(() => expect(get).toHaveBeenCalledWith("/compras/peticiones-oferta/lista?pendientes=true"));
    expect(donde(router)).toBe("/peticiones-oferta?situacion=Pendientes");
  });

  it("una nueva lleva artículos, líneas sin artículo y proveedores con ficha o sin ella", async () => {
    rutas["/compras/peticiones-oferta/proveedores"] = [{ id: "pr7", nombre: "Papelera Este SL", articulos: 1, habitual: true }];
    rutas["/compras/peticiones-oferta/po9"] = peticionOferta({ id: "po9", numero: "PO2026/00009" });
    post.mockResolvedValue(rutas["/compras/peticiones-oferta/po9"]);
    montar("/peticiones-oferta/nuevo");
    fireEvent.click(await screen.findByRole("button", { name: /Crear petición/ }));
    expect(await screen.findByText("La petición no tiene líneas.")).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Añadir un artículo"), { target: { value: "papel" } });
    fireEvent.mouseDown(await screen.findByRole("option", { name: /Papel A4/ }));
    await waitFor(() => expect(valor("Precio de referencia de Papel A4")).toBe("18"));
    escribir("Cantidad de Papel A4", "30");
    pulsar("Especificaciones de Papel A4");
    escribir("Especificaciones de Papel A4", "80 g, blanco");
    pestana(/Proveedores/);
    fireEvent.click(await screen.findByRole("button", { name: /Papelera Este SL/ }));
    pulsar("Proveedor sin ficha");
    escribir("Nombre del proveedor 2", "Resmas Sur SL");
    escribir("Email de Resmas Sur SL", "ventas@resmas.example");
    pulsar(/Crear petición/);
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/peticiones-oferta", expect.objectContaining({
      lineas: [expect.objectContaining({ productoId: "p1", cantidad: 30, especificaciones: "80 g, blanco" })],
      proveedores: [{ proveedorId: "pr7", nombre: "Papelera Este SL", email: null }, { proveedorId: null, nombre: "Resmas Sur SL", email: "ventas@resmas.example" }],
    })));
  });

  it("desde lo solicitado trae lo pendiente y a quien se sugiere", async () => {
    rutas["/compras/solicitudes/por-pedir"] = [
      lineaPorPedir("s1l1", "Guantes", { cantidad: 40, pendiente: 25, unidad: "par", precioEstimado: 2.35, proveedorTexto: "Protección Turia SL", fechaNecesaria: "2099-01-10" }),
      lineaPorPedir("s1l2", "Cascos", { cantidad: 5, proveedorTexto: "protección turia sl", fechaNecesaria: "2099-01-10" }), lineaPorPedir("s2l1", "Sillas", { solicitudId: "s2" }),
    ];
    montar("/peticiones-oferta/nuevo?solicitud=s1");
    await waitFor(() => expect(valor("Cantidad de Guantes")).toBe("25"));
    expect(valor("Fecha necesaria")).toBe("2099-01-10");
    expect(screen.queryByLabelText("Cantidad de Sillas")).not.toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "Proveedores (1)" })).toBeInTheDocument();
  });

  it("la comparativa se adjudica al mejor precio y enseña los pedidos hechos", async () => {
    post.mockResolvedValue([{ proveedor: "Cartonajes Norte SL", pedidoId: "pc1", numero: "PC2026/00020", situacion: "Borrador", total: 60, divisa: "EUR", error: null }]);
    montar("/peticiones-oferta/po2");
    const tabla = await screen.findByRole("table", { name: "Comparativa de ofertas" });
    expect(within(tabla).queryByText("Cajas Este SL")).not.toBeInTheDocument();
    pulsar("Mejor precio por línea");
    expect(screen.getByRole("toolbar", { name: "Adjudicación" })).toHaveTextContent("2 líneas · 2 pedidos · 90,00 €");
    fireEvent.click(screen.getByLabelText("Cartón a Cartonajes Norte SL"));
    expect(screen.getByRole("toolbar", { name: "Adjudicación" })).toHaveTextContent("2 líneas · 1 pedido · 100,00 €");
    fireEvent.click(screen.getByLabelText("Guardar los precios en los artículos"));
    pulsar("Adjudicar y confirmar");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/peticiones-oferta/po2/adjudicar", {
      confirmar: true, guardarPrecios: true, lineas: [{ lineaId: "l1", ofertaId: "o1", cantidad: 10 }, { lineaId: "l2", ofertaId: "o1", cantidad: 10 }],
    }));
    expect(await screen.findByText("PC2026/00020")).toBeInTheDocument();
  });

  it("una línea se reparte entre varios proveedores", async () => {
    post.mockResolvedValue([]);
    montar("/peticiones-oferta/po2");
    await screen.findByRole("table", { name: "Comparativa de ofertas" });
    pulsar("Repartir Film");
    escribir("Cantidad de Film para Cartonajes Norte SL", "6");
    expect(screen.getByText("Sin adjudicar: 4")).toBeInTheDocument();
    escribir("Cantidad de Film para Embalajes Sur SL", "4");
    pulsar("Adjudicar");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/peticiones-oferta/po2/adjudicar", { confirmar: false, guardarPrecios: false, lineas: [{ lineaId: "l1", ofertaId: "o1", cantidad: 6 }, { lineaId: "l1", ofertaId: "o2", cantidad: 4 }] }));
  });

  it("la oferta se registra en la divisa del proveedor", async () => {
    rutas["/compras/peticiones-oferta/po1"] = peticionOferta({ situacion: "Enviada", ofertas: [ofertaDe("o1", "Cartonajes Norte SL", { proveedorId: "pr4", estado: "Enviada", enviadaEn: "2026-12-02T10:00:00Z" })] });
    rutas["/tipos-cambio/divisas"] = [{ codigo: "USD", nombre: "Dólar estadounidense", simbolo: "$", porEuro: 1.1 }];
    put.mockResolvedValue({ ...(rutas["/compras/peticiones-oferta/po1"] as PeticionOferta), situacion: "Respondida" });
    montar("/peticiones-oferta/po1");
    fireEvent.click(await screen.findByRole("tab", { name: /Proveedores/ }));
    pulsar("Registrar oferta de Cartonajes Norte SL");
    const dialogo = await screen.findByRole("dialog");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Guardar oferta" }));
    expect(await within(dialogo).findByText("Indica el precio de alguna línea.")).toBeInTheDocument();
    escribir("Número de oferta", "Q-90");
    escribir("Precio de Film", "5.5");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Guardar oferta" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/compras/peticiones-oferta/po1/proveedores/o1/oferta", expect.objectContaining({ referencia: "Q-90", divisa: "USD", precios: [expect.objectContaining({ lineaId: "l1", precio: 5.5 })] })));
  });

  it("al enviarla se guarda antes lo escrito y se dice a quién no ha llegado", async () => {
    const borrador = peticionOferta({ ofertas: [ofertaDe("o1", "Norte SL", { email: "a@norte.example" }), ofertaDe("o2", "Sur SL", { email: "b@sur.example" }), ofertaDe("o3", "Este SL")] });
    rutas["/compras/peticiones-oferta/po1"] = borrador;
    put.mockResolvedValue({ ...borrador, asunto: "Film" });
    post.mockResolvedValue([{ ofertaId: "o1", proveedor: "Norte SL", para: "a@norte.example", problema: null }, { ofertaId: "o2", proveedor: "Sur SL", para: null, problema: "El servidor de correo ha rechazado el envío." }]);
    montar("/peticiones-oferta/po1");
    fireEvent.change(await screen.findByLabelText("Asunto"), { target: { value: "Film" } });
    pulsar(/^Enviar/);
    const dialogo = await screen.findByRole("dialog");
    expect(put).toHaveBeenCalledWith("/compras/peticiones-oferta/po1", expect.objectContaining({ asunto: "Film" }));
    expect(within(dialogo).getByLabelText(/Este SL/)).toBeDisabled();
    fireEvent.click(within(dialogo).getByRole("button", { name: "Enviar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/peticiones-oferta/po1/enviar", { ofertaIds: ["o1", "o2"] }));
    expect(await within(dialogo).findByText("El servidor de correo ha rechazado el envío.")).toBeInTheDocument();
    expect(within(dialogo).getByLabelText(/Norte SL/)).not.toBeChecked();
  });

  it("con pedidos solo se consulta y se cierra lo que falta", async () => {
    rutas["/compras/peticiones-oferta/po2"] = {
      ...RESPONDIDA, situacion: "AdjudicadaParcial", ofertas: [{ ...NORTE_OF, conPedidos: true }, SUR_OF],
      lineas: [lineaPeticion("l1", "Film", { pendiente: 0, pedidos: [{ id: "pc1", numero: "PC2026/00020", situacion: "Confirmado", proveedor: "Cartonajes Norte SL", cantidad: 10, ofertaId: "o1" }] }), lineaPeticion("l2", "Cartón")],
    } satisfies PeticionOferta;
    post.mockResolvedValue({ ...RESPONDIDA, situacion: "Cerrada", motivo: "Se compra más adelante" });
    montar("/peticiones-oferta/po2");
    await screen.findByRole("table", { name: "Comparativa de ofertas" });
    expect(screen.queryByRole("button", { name: /Guardar/ })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Anular" })).not.toBeInTheDocument();
    pestana(/Proveedores/);
    expect(screen.getByRole("button", { name: "Oferta de Cartonajes Norte SL" })).toHaveTextContent("Consultar oferta");
    expect(screen.getByRole("button", { name: "Oferta de Embalajes Sur SL" })).toHaveTextContent("Modificar oferta");
    pulsar("Cerrar petición");
    const dialogo = await screen.findByRole("dialog");
    fireEvent.change(within(dialogo).getByLabelText("Motivo"), { target: { value: "Se compra más adelante" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Cerrar petición" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/compras/peticiones-oferta/po2/cerrar", { motivo: "Se compra más adelante" }));
  });

  it("sin permiso de compras se consulta y se imprime", async () => {
    permisos.solo = ["compra.leer"];
    montar("/peticiones-oferta/po2");
    await screen.findByRole("table", { name: "Comparativa de ofertas" });
    for (const no of [/Guardar/, "Anular", "Repetir", "Mejor precio por línea"]) expect(screen.queryByRole("button", { name: no })).not.toBeInTheDocument();
    pulsar("Imprimir comparativa");
    await waitFor(() => expect(archivo).toHaveBeenCalledWith("/compras/peticiones-oferta/po2/comparativa"));
  });
});
