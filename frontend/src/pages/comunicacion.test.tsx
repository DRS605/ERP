import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Avisos } from "./Avisos";
import { Consolidacion } from "./Consolidacion";

function montar(C: () => React.JSX.Element) {
  return render(<ProveedorToast><C /></ProveedorToast>);
}

describe("Avisos y Consolidación", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); });

  it("Avisos lista la bandeja y envía un aviso nuevo", async () => {
    get.mockImplementation((r: string) => {
      if (r.startsWith("/avisos?buzon=recibidos")) return Promise.resolve([{ id: "av1", deUsuarioId: "u2", deNombre: "Ana", paraUsuarioId: "u1", paraNombre: "Yo", asunto: "Revisar factura", mensaje: "Mira la FA-5", prioridad: "Normal", refTipo: null, refId: null, refTexto: null, refRuta: null, loteId: null, destinoEtiqueta: null, hiloId: "h1", leido: false, creadoEn: "2026-12-10T09:00:00Z" }]);
      if (r === "/avisos/no-leidos") return Promise.resolve({ total: 1 });
      if (r === "/usuarios") return Promise.resolve([{ usuarioId: "u1", nombre: "Yo", esYo: true }, { usuarioId: "u2", nombre: "Ana", esYo: false }]);
      return Promise.resolve([]);
    });
    post.mockResolvedValue({});
    montar(Avisos);
    expect(await screen.findByText("Revisar factura")).toBeInTheDocument();
    expect(screen.getByText("1 sin leer")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Nuevo aviso"));
    fireEvent.change(await screen.findByLabelText("Destinatario"), { target: { value: "u2" } });
    fireEvent.change(screen.getByLabelText("Asunto"), { target: { value: "Hola" } });
    fireEvent.change(screen.getByLabelText("Mensaje"), { target: { value: "Prueba" } });
    fireEvent.click(screen.getByText("Enviar"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/avisos", expect.objectContaining({ paraUsuarioId: "u2", asunto: "Hola" })));
  });

  it("cada usuario decide los avisos que recibe por correo", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r === "/avisos/preferencias" ? { porCorreo: null, deLaEmpresa: "Importantes", direccion: "ana@empresa.es", disponible: false } : []));
    put.mockResolvedValue({});
    montar(Avisos);
    fireEvent.click(await screen.findByRole("button", { name: "Avisos por correo" }));
    const cuales = await screen.findByLabelText("Avisos enviados a ana@empresa.es");
    expect(screen.getByRole("option", { name: "Según empresa (Aprobaciones y prioridad alta)" })).toBeInTheDocument();
    expect(screen.getByRole("status")).toHaveTextContent("El servidor no tiene configurado el correo saliente.");
    fireEvent.change(cuales, { target: { value: "Todos" } });
    fireEvent.click(screen.getByRole("button", { name: "Guardar" }));
    await waitFor(() => expect(put).toHaveBeenCalledWith("/avisos/preferencias", { porCorreo: "Todos" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
  });

  it("Consolidación muestra el cuadro del grupo por sociedad", async () => {
    get.mockImplementation((r: string) => Promise.resolve(r.startsWith("/grupo/consolidado")
      ? { ejercicio: 2026, sociedadesGrupo: 2, sociedadesVisibles: 2, ventas: 50000, gastos: 30000, resultado: 20000, tesoreria: 15000, sociedades: [{ empresaId: "e1", sociedad: "Matriz SL", ventas: 50000, gastos: 30000, resultado: 20000, tesoreria: 15000 }] }
      : {}));
    montar(Consolidacion);
    expect(await screen.findByText("Matriz SL")).toBeInTheDocument();
    expect(screen.getByText("Total grupo")).toBeInTheDocument();
  });
});
