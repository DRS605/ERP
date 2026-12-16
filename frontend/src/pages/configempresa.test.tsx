import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Personalizacion } from "./Personalizacion";
import { Integraciones } from "./Integraciones";
import { Auditoria } from "./Auditoria";

function montar(C: () => React.JSX.Element) {
  return render(<ProveedorToast><C /></ProveedorToast>);
}

describe("Configuración de empresa (2): personalización, integraciones, auditoría", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); del.mockReset(); });

  it("Personalización lista campos de una entidad y crea uno nuevo", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/personalizacion/entidades") return Promise.resolve([{ clave: "cliente", nombre: "Cliente" }]);
      if (r.startsWith("/personalizacion/campos")) return Promise.resolve([{ id: "c1", entidad: "cliente", clave: "color_favorito", etiqueta: "Color favorito", tipo: "Texto", obligatorio: false, orden: 1, opciones: [], activo: true }]);
      return Promise.resolve([]);
    });
    post.mockResolvedValue({ id: "c2" });
    montar(Personalizacion);
    expect(await screen.findByText("Color favorito")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Nuevo campo"));
    fireEvent.change(await screen.findByLabelText("Etiqueta"), { target: { value: "Observaciones" } });
    fireEvent.click(screen.getByText("Crear"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/personalizacion/campos", expect.objectContaining({ entidad: "cliente", etiqueta: "Observaciones", tipo: "Texto" })));
  });

  it("Integraciones crea una clave API y muestra el secreto una vez", async () => {
    get.mockImplementation((r: string) => {
      if (r === "/integraciones/claves") return Promise.resolve([]);
      if (r === "/integraciones/webhooks") return Promise.resolve([]);
      if (r === "/integraciones/eventos") return Promise.resolve(["factura.emitida"]);
      return Promise.resolve([]);
    });
    post.mockResolvedValue({ id: "k1", nombre: "TPV", prefijo: "ak_abc", secreto: "s3cr3t0" });
    montar(Integraciones);
    await screen.findByText("No hay claves API.");
    fireEvent.click(screen.getByText("Nueva clave"));
    fireEvent.change(await screen.findByLabelText(/Nombre/), { target: { value: "TPV" } });
    fireEvent.click(screen.getByText("Crear"));
    await waitFor(() => expect(post).toHaveBeenCalledWith("/integraciones/claves", { nombre: "TPV" }));
    expect(await screen.findByText(/s3cr3t0/)).toBeInTheDocument();
  });

  it("Auditoría lista los registros recientes", async () => {
    get.mockResolvedValue([{ id: "a1", usuarioId: "u1", usuarioNombre: "Demo", accion: "Crear factura", metodo: "POST", ruta: "/facturas", codigoEstado: 201, ocurridoEn: "2026-12-10T09:30:00Z" }]);
    montar(Auditoria);
    expect(await screen.findByText("Crear factura")).toBeInTheDocument();
    expect(screen.getByText("201")).toBeInTheDocument();
  });
});
