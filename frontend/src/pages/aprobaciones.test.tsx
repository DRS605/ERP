import { describe, it, expect, vi, beforeEach } from "vitest";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { createMemoryRouter, RouterProvider, useLocation } from "react-router-dom";
import { facturaPorAprobar, pasoAprobacion, reglaAprobacion, solicitudAprobacion } from "../lib/aprobaciones.fixture";
import type { SolicitudAprobacion } from "../lib/aprobaciones";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, tienePermiso } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), tienePermiso: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));
vi.mock("../lib/sesion", () => ({ sesion: { tienePermiso, usuario: { id: "u1", nombre: "Ana" } } }));

import { AvisoAprobacion } from "../components/Aprobacion";
import { Aprobaciones } from "./Aprobaciones";
import { ReglasAprobacion } from "./ReglasAprobacion";

const Donde = () => { const l = useLocation(); return <p>{l.pathname + l.search}</p>; };
const montar = (ruta: string) => render(
  <ProveedorToast>
    <RouterProvider router={createMemoryRouter([{ path: "/aprobaciones/:id?", element: <Aprobaciones /> }, { path: "/reglas-aprobacion/:id?", element: <ReglasAprobacion /> }, { path: "*", element: <Donde /> }], { initialEntries: [ruta] })} />
  </ProveedorToast>);
const APROBADORES = [{ id: "u1", nombre: "Ana" }, { id: "u2", nombre: "Jefa de compras" }, { id: "u3", nombre: "Dirección" }];
function responder(rutas: Record<string, unknown>) {
  get.mockImplementation((r: string) => {
    if (r in rutas) return Promise.resolve(rutas[r]);
    if (r === "/aprobaciones/aprobadores") return Promise.resolve(APROBADORES);
    return Promise.resolve([]);
  });
}
const pulsar = (nombre: string) => fireEvent.click(screen.getByRole("button", { name: nombre }));

describe("Aprobaciones", () => {
  beforeEach(() => { [get, post, put, del].forEach((f) => f.mockReset()); tienePermiso.mockReturnValue(true); });

  it("enseña las que esperan la firma de quien entra y aprueba varias de una vez: la que falla no impide las demás", async () => {
    const [una, otra] = [solicitudAprobacion(), solicitudAprobacion({ id: "so2", referencia: "FC2026/00007 · Taller Ruiz", tipoDocumento: "Gasto", tipoNombre: "Factura de compra", documentoId: "g1", importe: 500 })];
    responder({ "/aprobaciones/solicitudes?porFirmar=true": [una, otra] });
    post.mockImplementation((r: string) => (r.includes("so2") ? Promise.reject(new Error("La solicitud ya está resuelta.")) : Promise.resolve({ ...una, puedoResolver: false })));
    montar("/aprobaciones");
    const fila = (await screen.findByText(una.referencia)).closest("tr")!;
    expect(fila).toHaveTextContent("Compras (1 de 2)Jefa de compras");
    fireEvent.click(screen.getByLabelText("Seleccionar todas"));
    const barra = screen.getByRole("toolbar");
    expect(barra.textContent?.replace(/\u00a0/g, " ")).toContain("2 seleccionadas · 6.500,00 €");
    fireEvent.click(within(barra).getByRole("button", { name: "Aprobar" }));
    expect(await screen.findByText("FC2026/00007 · Taller Ruiz: La solicitud ya está resuelta.")).toBeInTheDocument();
    expect(await screen.findByText("Firma registrada.")).toBeInTheDocument();
    expect(post).toHaveBeenCalledWith("/aprobaciones/solicitudes/so1/aprobar", { comentario: null });

    fireEvent.click(screen.getByRole("button", { name: "Todas" }));
    fireEvent.change(screen.getByLabelText("Estado"), { target: { value: "Rechazada" } });
    fireEvent.change(screen.getByLabelText("Documento"), { target: { value: "Gasto" } });
    await waitFor(() => expect(get).toHaveBeenCalledWith("/aprobaciones/solicitudes?estado=Rechazada&tipo=Gasto"));
  });

  it("quien no aprueba solo tiene las que ha solicitado", async () => {
    tienePermiso.mockReturnValue(false);
    responder({ "/aprobaciones/solicitudes?mias=true": [solicitudAprobacion({ puedoResolver: false })] });
    montar("/aprobaciones");
    fireEvent.click(await screen.findByText("PC2026/00004 · Riegos Sur SL"));
    expect(await screen.findByText("/pedidos-compra/pc1")).toBeInTheDocument();
    expect(screen.queryByText("Reglas de aprobación")).not.toBeInTheDocument();
    expect(screen.queryByText("Pendientes de mi firma")).not.toBeInTheDocument();
  });

  it("la ficha enseña las firmas y aprueba con un comentario o rechaza con su motivo", async () => {
    const s = solicitudAprobacion();
    const firmada: SolicitudAprobacion = { ...s, puedoResolver: false, pasos: [pasoAprobacion({ nombre: "Compras", estado: "Aprobado", firma: "Marta", enNombreDe: "Jefa de compras", en: "2026-12-10T10:00:00Z", comentario: "Conforme" }), { ...s.pasos[1], estado: "Pendiente" }] };
    responder({ "/aprobaciones/solicitudes/so1": s });
    post.mockResolvedValue(firmada);
    montar("/aprobaciones/so1");
    expect((await screen.findByText("Gerencia")).closest("tr")).toHaveTextContent("DirecciónEn espera");
    pulsar("Rechazar");
    let dialogo = screen.getByRole("dialog");
    fireEvent.click(within(dialogo).getByRole("button", { name: "Rechazar" }));
    expect(await within(dialogo).findByText("Indica el motivo.")).toBeInTheDocument();
    fireEvent.click(within(dialogo).getByRole("button", { name: "Cancelar" }));

    pulsar("Aprobar");
    dialogo = screen.getByRole("dialog");
    fireEvent.change(within(dialogo).getByLabelText("Comentario"), { target: { value: " Conforme " } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Aprobar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/aprobaciones/solicitudes/so1/aprobar", { comentario: "Conforme" }));
    expect(await screen.findByText(`${s.referencia}: firma registrada. Pendiente Gerencia.`)).toBeInTheDocument();
    expect((await screen.findByText("Marta")).closest("tr")).toHaveTextContent("AprobadoMartaEn sustitución de Jefa de compras");
    expect(screen.queryByRole("button", { name: "Aprobar" })).not.toBeInTheDocument();
  });

  it("la factura de venta se ve entera antes de aprobarla, y si no se ha podido emitir se reintenta o se descarta", async () => {
    const s = solicitudAprobacion({ tipoDocumento: "Factura", tipoNombre: "Factura de venta", documentoId: "sf1", referencia: "Hoteles Mar SL", importe: 2178, estado: "Aprobada", puedoResolver: false, incidencia: "El cliente está de baja.", pasos: [pasoAprobacion({ estado: "Aprobado", firma: "Jefa" })] });
    responder({ "/aprobaciones/solicitudes/so1": s, "/aprobaciones/solicitudes/so1/factura": facturaPorAprobar() });
    post.mockImplementation((r: string) => Promise.resolve(r.endsWith("/descartar") ? { ...s, estado: "Anulada", incidencia: null } : s));
    montar("/aprobaciones/so1");
    expect((await screen.findByText("Instalación")).closest("tr")!.textContent!.replace(/\u00a0/g, " ")).toBe("Instalación21.000,00 €10 %1.800,00 €");
    expect(screen.getByRole("alert")).toHaveTextContent("El cliente está de baja.");
    expect(screen.getByText("Con incidencia")).toBeInTheDocument();
    pulsar("Reintentar");
    await waitFor(() => expect(post).toHaveBeenCalledWith("/aprobaciones/solicitudes/so1/reintentar"));
    pulsar("Descartar");
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Descartar" }));
    expect(await screen.findByText("Documento descartado.")).toBeInTheDocument();
    expect(await screen.findByText("Anulada")).toBeInTheDocument();
  });

  it("en la ficha del documento dice qué firma falta y deja darla a quien le toca", async () => {
    const onResuelta = vi.fn();
    post.mockResolvedValue(solicitudAprobacion({ estado: "Aprobada", pasos: [] }));
    const { rerender } = render(<ProveedorToast><AvisoAprobacion solicitudes={[solicitudAprobacion({ id: "vieja", estado: "Anulada" }), solicitudAprobacion()]} onResuelta={onResuelta}>Requiere aprobación.</AvisoAprobacion></ProveedorToast>);
    expect(screen.getByRole("note")).toHaveTextContent("Requiere aprobación. Compras: Jefa de compras.");
    pulsar("Aprobar");
    fireEvent.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Aprobar" }));
    await waitFor(() => expect(onResuelta).toHaveBeenCalled());
    rerender(<ProveedorToast><AvisoAprobacion solicitudes={[solicitudAprobacion({ puedoResolver: false })]} onResuelta={onResuelta}>Requiere aprobación.</AvisoAprobacion></ProveedorToast>);
    expect(screen.queryByRole("button", { name: "Aprobar" })).not.toBeInTheDocument();
    expect(screen.getByText("Ver solicitud")).toBeInTheDocument();
  });

  it("registra la sustitución propia y quita la que ya no hace falta", async () => {
    tienePermiso.mockImplementation((p: string) => p === "aprobacion.aprobar");
    responder({ "/aprobaciones/sustituciones": [{ id: "su1", usuarioId: "u1", usuario: "Ana", sustitutoId: "u3", sustituto: "Dirección", desde: "2026-08-01", hasta: "2026-08-15", vigente: true },
      { id: "su2", usuarioId: "u2", usuario: "Jefa de compras", sustitutoId: "u3", sustituto: "Dirección", desde: "2027-08-01", hasta: "2027-08-15", vigente: false }] });
    post.mockResolvedValue({});
    del.mockResolvedValue(undefined);
    montar("/aprobaciones");
    fireEvent.click(await screen.findByRole("button", { name: "Sustituciones" }));
    const dialogo = await screen.findByRole("dialog");
    expect(await within(dialogo).findByText("Vigente")).toBeInTheDocument();
    expect(within(dialogo).getByLabelText("Aprobador")).toBeDisabled();
    expect(within(dialogo).queryByLabelText("Quitar la sustitución de Jefa de compras")).not.toBeInTheDocument();
    fireEvent.click(within(dialogo).getByLabelText("Quitar la sustitución de Ana"));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/aprobaciones/sustituciones/su1"));
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar" }));
    expect(await within(dialogo).findByText("Indica el aprobador y su sustituto.")).toBeInTheDocument();
    fireEvent.change(within(dialogo).getByLabelText("Sustituto"), { target: { value: "u2" } });
    fireEvent.change(within(dialogo).getByLabelText("Desde"), { target: { value: "2026-12-24" } });
    fireEvent.change(within(dialogo).getByLabelText("Hasta"), { target: { value: "2027-01-07" } });
    fireEvent.click(within(dialogo).getByRole("button", { name: "Registrar" }));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/aprobaciones/sustituciones", { usuarioId: "u1", sustitutoId: "u2", desde: "2026-12-24", hasta: "2027-01-07" }));
  });

  it("una regla tiene varios niveles, cada uno con su importe, su nombre y sus aprobadores", async () => {
    responder({ "/aprobaciones/reglas": [reglaAprobacion()] });
    put.mockResolvedValue({});
    montar("/reglas-aprobacion");
    const fila = (await screen.findByText("Pedido de compra")).closest("tr")!;
    await waitFor(() => expect(fila.textContent!.replace(/\u00a0/g, " ")).toContain("Compras · desde 1.000,00 €Jefa de comprasGerencia · desde 5.000,00 €Cualquier usuario con permiso"));
    fireEvent.click(fila);
    expect(await screen.findByLabelText("Documento")).toBeDisabled();
    fireEvent.click(screen.getByLabelText("Quitar a Jefa de compras del nivel 1"));
    fireEvent.change(screen.getByLabelText("Añadir aprobador al nivel 1"), { target: { value: "u3" } });
    pulsar("+ Nivel");
    fireEvent.change(screen.getByLabelText("Importe desde del nivel 3"), { target: { value: "20000" } });
    fireEvent.change(screen.getByLabelText("Nombre del nivel 3"), { target: { value: "Consejo" } });
    pulsar("Guardar");
    await waitFor(() => expect(put).toHaveBeenCalledWith("/aprobaciones/reglas", {
      tipoDocumento: "Pedido", centroCosteId: null, activa: true,
      niveles: [{ desde: 1000, nombre: "Compras", aprobadores: ["u3"] }, { desde: 5000, nombre: "Gerencia", aprobadores: [] }, { desde: 20000, nombre: "Consejo", aprobadores: [] }],
    }));
    expect(await screen.findByText("Regla guardada.")).toBeInTheDocument();
  });

  it("no crea una segunda regla para el mismo documento y centro, y la que sobra se elimina", async () => {
    responder({ "/aprobaciones/reglas": [reglaAprobacion()] });
    del.mockResolvedValue(undefined);
    montar("/reglas-aprobacion");
    await screen.findByText("Pedido de compra");
    pulsar("+ Nueva regla");
    fireEvent.change(await screen.findByLabelText("Documento"), { target: { value: "Pedido" } });
    pulsar("Guardar");
    expect(await screen.findByText("Ya existe una regla para ese documento y centro de coste.")).toBeInTheDocument();
    expect(put).not.toHaveBeenCalled();
    pulsar("Cancelar");
    fireEvent.click((await screen.findByText("Pedido de compra")).closest("tr")!);
    fireEvent.click(await screen.findByRole("button", { name: "Eliminar" }));
    fireEvent.click(within(screen.getByRole("alertdialog")).getByRole("button", { name: "Eliminar" }));
    await waitFor(() => expect(del).toHaveBeenCalledWith("/aprobaciones/reglas/ra1"));
  });
});
