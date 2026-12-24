// AL4 en React: traspasos entre almacenes con documento, lo que está en camino y su recepción.
import { beforeEach, describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider } from "react-router-dom";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, archivo } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso: () => true, token: "t", usuario: null, empresa: null } }));

import type { DocumentoAlmacen, LineaDocumento, MotivoAlmacen } from "../lib/documentosAlmacen";
import { cuerpoRecepcion, loQueNoLlego, recepcionDe } from "../lib/traspasos";
import { DocumentosAlmacen } from "./DocumentosAlmacen";

const motivo = (id: string, nombre: string, mas: Partial<MotivoAlmacen>): MotivoAlmacen => ({
  id, codigo: id.toUpperCase(), nombre, clase: "General", paraEntradas: false, paraSalidas: false, paraRegularizaciones: false, paraConsumos: false, paraTraspasos: false, pideExplicacion: false, activo: true, ...mas,
});
const MOTIVOS = [
  motivo("reponer", "Reponer existencias", { paraTraspasos: true }), motivo("rotura", "Rotura o deterioro", { clase: "Rotura", paraSalidas: true }),
  motivo("robo", "Robo o extravío", { clase: "Robo", paraSalidas: true, pideExplicacion: true }),
];
const linea = (id: string, articulo: string, mas: Partial<LineaDocumento>): LineaDocumento => ({
  id, orden: 1, productoId: articulo, codigo: articulo.toUpperCase(), articulo, unidad: "caja", cantidad: 10, habia: null, variacion: 0, ubicacionId: null, ubicacion: null, lote: null, loteId: null, caducidad: null,
  fechaFabricacion: null, loteProveedor: null, costeUnitario: 2, costeEstimado: true, importe: 0, centroCosteId: null, centroCoste: null, exacta: true, observaciones: null, recibida: 0, perdida: 0, devuelta: 0, enCamino: 10, ...mas,
});
const TRASPASO: DocumentoAlmacen = {
  id: "t1", tipo: "Traspaso", estado: "Enviado", numero: "TRA2026/000001", fecha: "2026-12-20", almacenId: "a1", almacen: "Central", motivoId: "reponer", motivo: "Reponer existencias", clase: "General",
  proveedorId: null, proveedor: null, referencia: null, persona: null, centroCosteId: null, centroCoste: null, proyectoId: null, proyecto: null, observaciones: null, importe: 0,
  creadoPorNombre: "Rosa", creadoEn: "2026-12-20T09:00:00Z", registradoPorNombre: "Rosa", registradoEn: "2026-12-20T09:05:00Z", anuladoPorNombre: null, anuladoEn: null, motivoAnulacion: null,
  almacenDestinoId: "a2", almacenDestino: "Tienda", recepcionAparte: true, transportistaId: "tr1", transportista: "Fríos del Sur", matricula: "1234BBB", bultos: 4, peso: 25, recepciones: [],
  lineas: [linea("l1", "Zumo", { lote: "Z-1", peso: 20 }), linea("l2", "Agua", { orden: 2, peso: 5 })],
};
const RECIBIDO: DocumentoAlmacen = {
  ...TRASPASO, estado: "Registrado", importe: -6,
  lineas: [linea("l1", "Zumo", { lote: "Z-1", recibida: 7, perdida: 3, enCamino: 0 }), linea("l2", "Agua", { recibida: 10, enCamino: 0 })],
  recepciones: [{ id: "r1", orden: 1, fecha: "2026-12-21", persona: "Luis", observaciones: null, motivoBaja: "Rotura o deterioro", creadoEn: "2026-12-21T09:00:00Z", usuario: "Rosa",
    lineas: [{ lineaId: "l1", recibida: 7, ubicacionId: "t-1", ubicacion: "T-01", perdida: 3, devuelta: 0 }, { lineaId: "l2", recibida: 10, ubicacionId: null, ubicacion: null, perdida: 0, devuelta: 0 }] }],
};

const BASE: Record<string, unknown> = {
  "/inventario/documentos": { documentos: [{ ...TRASPASO, articulos: "Zumo y 1 más", lineas: 2, usuario: "Rosa", llego: null, conDiferencias: false }], hayMas: false },
  "/inventario/documentos/t1": TRASPASO,
  "/inventario/motivos": MOTIVOS,
  "/inventario/almacenes": [
    { id: "a1", codigo: "C", nombre: "Central", activo: true, esPrincipal: true }, { id: "a2", codigo: "T", nombre: "Tienda", activo: true }, { id: "a3", codigo: "N", nombre: "Nave", activo: true },
    { id: "a4", codigo: "V", nombre: "Viejo", activo: true, bloqueado: true }, { id: "at", codigo: "TRAN", nombre: "En tránsito", activo: true, tipo: "Transito" },
  ],
  "/productos": [], "/productos/p": { id: "p", referencia: "PAPEL", nombre: "Papel", unidad: "paquete", seguimiento: "Ninguno" },
  "/transportistas": [{ id: "tr1", codigo: "FRI", nombre: "Fríos del Sur", activo: true, vehiculos: [{ matricula: "1234BBB" }] }],
};
const UBICACIONES: Record<string, unknown> = { a1: [{ id: "u1", almacenId: "a1", codigo: "B-01", nombre: null, activa: true }, { id: "u2", almacenId: "a1", codigo: "B-02", nombre: null, activa: true }], a2: [{ id: "t-1", almacenId: "a2", codigo: "T-01", nombre: null, activa: true }] };
const responder = (mas: Record<string, unknown> = {}) => get.mockImplementation((r: string) => {
  const [ruta, consulta] = r.split("?");
  return Promise.resolve(ruta === "/inventario/ubicaciones" ? UBICACIONES[new URLSearchParams(consulta).get("almacenId") ?? ""] ?? [] : { ...BASE, ...mas }[ruta] ?? []);
});
function montar(ruta: string) {
  const router = createMemoryRouter([
    { path: "/documentos-almacen/:id?", element: <DocumentosAlmacen key="d" /> }, { path: "/traspasos/:id?", element: <DocumentosAlmacen key="t" traspasos /> }, { path: "*", element: <p>otra pantalla</p> },
  ], { initialEntries: [ruta] });
  render(<ProveedorToast><RouterProvider router={router} /></ProveedorToast>);
  return router;
}
const escribir = (etiqueta: string | RegExp, valor: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value: valor } });

describe("Traspasos", () => {
  beforeEach(() => {
    [get, post, put, del, archivo].forEach((f) => f.mockReset());
    responder();
  });

  it("tienen su lista, con de dónde a dónde van y lo que está en camino; no salen en Entradas y salidas", async () => {
    const router = montar("/traspasos");
    const fila = (await screen.findByText("TRA2026/000001")).closest("tr")!;
    expect(within(fila).getByText("Tienda")).toBeInTheDocument();
    expect(within(fila).getByText("En camino")).toBeInTheDocument();
    expect(get).toHaveBeenCalledWith("/inventario/documentos?tipo=Traspaso");
    escribir("Estado", "Enviado");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/inventario/documentos?tipo=Traspaso&estado=Enviado"));
    fireEvent.click(await screen.findByText("TRA2026/000001"));
    expect(await screen.findByRole("heading", { name: "Traspaso TRA2026/000001" })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/traspasos/t1");
    await router.navigate("/documentos-almacen");
    await waitFor(() => expect(get).toHaveBeenCalledWith("/inventario/documentos?sinTraspasos=true"));
    expect(screen.queryByRole("option", { name: "Traspasos" })).not.toBeInTheDocument();
  });

  it("se envía de un almacén a otro diciendo quién lo lleva", async () => {
    post.mockResolvedValue(TRASPASO);
    montar("/traspasos/nuevo?productoId=p");
    expect(await screen.findByRole("heading", { name: "Nuevo traspaso" })).toBeInTheDocument();
    await waitFor(() => expect(screen.getByLabelText("Origen")).toHaveValue("a1"));
    // De lo que está en tránsito no se saca, y a un almacén bloqueado no se lleva nada.
    const nombres = (e: string) => within(screen.getByLabelText(e)).getAllByRole("option").map((o) => o.textContent);
    expect(nombres("Origen")).toEqual(["Central", "Tienda", "Nave", "Viejo (bloqueado)"]);
    expect(nombres("Destino:")).toEqual(["Sin elegir", "Central, a otra ubicación", "Tienda", "Nave"]);
    escribir("Enviado, línea 1", "8");
    fireEvent.click(screen.getByText("Enviar"));
    expect(await screen.findByRole("alert")).toHaveTextContent("Selecciona el almacén de destino.");
    escribir("Destino:", "a2");
    escribir("Transportista", "tr1");
    escribir("Matrícula", "1234BBB");
    escribir("Bultos", "4");
    fireEvent.change(await screen.findByLabelText("Ubicación de destino, línea 1"), { target: { value: "t-1" } });
    fireEvent.click(screen.getByText("Enviar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/documentos", expect.objectContaining({
      tipo: "Traspaso", almacenId: "a1", almacenDestinoId: "a2", recepcionAparte: true, transportistaId: "tr1", matricula: "1234BBB", bultos: 4, motivoId: "reponer", registrar: true,
      lineas: [{ productoId: "p", cantidad: 8, ubicacionId: null, lote: null, observaciones: null, exacta: false, ubicacionDestinoId: "t-1" }],
    })));
    expect(await screen.findByText("Traspaso enviado: TRA2026/000001. Registra la recepción a su llegada.")).toBeInTheDocument();
  });

  it("dentro del mismo almacén solo cambia de ubicación: ni viaja ni se recibe aparte", async () => {
    post.mockResolvedValue({ ...TRASPASO, estado: "Registrado", recepcionAparte: false });
    montar("/traspasos/nuevo?productoId=p&almacenId=a1&almacenDestinoId=a1");
    expect(await screen.findByLabelText("Ubicación de destino, línea 1")).toHaveValue("");
    expect(screen.queryByLabelText("Transportista")).not.toBeInTheDocument();
    expect(screen.queryByLabelText("Llegada prevista")).not.toBeInTheDocument();
    escribir("Enviado, línea 1", "2");
    escribir("Ubicación de destino, línea 1", "u2");
    fireEvent.click(screen.getByText("Registrar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/documentos", expect.objectContaining({ almacenDestinoId: "a1", recepcionAparte: false, transportistaId: null, bultos: null })));
  });

  it("al llegar se dice cuánto, dónde se deja y qué pasa con lo que falta", async () => {
    post.mockResolvedValue(RECIBIDO);
    montar("/traspasos/t1");
    fireEvent.click(await screen.findByRole("button", { name: "Recibir" }));
    const dialogo = within(screen.getByRole("dialog"));
    expect(dialogo.getByLabelText("Recibido, línea 1")).toHaveValue(10);
    expect(dialogo.queryByLabelText("Pendiente, línea 1")).not.toBeInTheDocument();
    fireEvent.change(dialogo.getByLabelText("Recibido, línea 1"), { target: { value: "7" } });
    fireEvent.change(dialogo.getByLabelText("Pendiente, línea 1"), { target: { value: "SeDaDeBaja" } });
    fireEvent.change(await dialogo.findByLabelText("Ubicación de destino, línea 1"), { target: { value: "t-1" } });
    fireEvent.change(dialogo.getByLabelText("Recibido por"), { target: { value: "Luis" } });
    fireEvent.click(dialogo.getByRole("button", { name: "Recibir" }));
    expect(await dialogo.findByRole("alert")).toHaveTextContent("Indica el motivo de la baja de lo no recibido.");
    fireEvent.change(dialogo.getByLabelText("Motivo de la baja"), { target: { value: "rotura" } });
    fireEvent.click(dialogo.getByRole("button", { name: "Recibir" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/inventario/documentos/t1/recibir", expect.objectContaining({
      persona: "Luis", motivoId: "rotura",
      lineas: [{ lineaId: "l1", cantidad: 7, ubicacionId: "t-1", falta: "SeDaDeBaja" }, { lineaId: "l2", cantidad: 10, ubicacionId: null, falta: "SigueEnCamino" }],
    })));
    // Queda recibido, con lo que no llegó y su valor a la vista.
    expect(await screen.findByText("3 cajas de baja")).toBeInTheDocument();
    expect(screen.getByText(/6,00/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Recibir" })).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole("tab", { name: "Recepción" }));
    expect(screen.getByText(/Recibido por Luis; registrado por Rosa/)).toBeInTheDocument();
    expect(screen.getByText("T-01")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("tab", { name: "Usuario" }));
    expect(screen.getByText("Enviado")).toBeInTheDocument();
    expect(screen.getByText("Recibido el 21/12/2026")).toBeInTheDocument();
  });
});

describe("Lo que se envía al recibir", () => {
  it("no admite más de lo que venía, ni una recepción sin nada, y pide la explicación que toque", () => {
    const f = recepcionDe(TRASPASO);
    const con = (cambio: Partial<(typeof f.lineas)[number]>) => ({ ...f, lineas: f.lineas.map((l) => ({ ...l, ...cambio })) });
    expect(() => cuerpoRecepcion(con({ llega: "11" }), MOTIVOS)).toThrow("Zumo: se esperan 10 cajas.");
    expect(() => cuerpoRecepcion(con({ llega: "" }), MOTIVOS)).toThrow("Indica la cantidad recibida");
    expect(cuerpoRecepcion(con({ llega: "", falta: "VuelveAlOrigen" }), MOTIVOS)).toMatchObject({ motivoId: null, lineas: [{ cantidad: 0, falta: "VuelveAlOrigen" }, { cantidad: 0 }] });
    expect(() => cuerpoRecepcion({ ...con({ llega: "9.5", falta: "SeDaDeBaja" }), motivoId: "robo" }, MOTIVOS)).toThrow("exige una explicación");
  });

  it("dice qué se hizo con lo que no llegó", () => {
    expect(loQueNoLlego({ perdida: 3, devuelta: 1, unidad: "caja" })).toEqual(["3 cajas de baja", "1 caja de vuelta"]);
    expect(loQueNoLlego({ unidad: "caja" })).toEqual([]);
  });
});
