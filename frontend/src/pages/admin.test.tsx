import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Usuarios } from "./Usuarios";
import { Roles } from "./Roles";

const DATOS: Record<string, unknown[]> = {
  "/usuarios": [{ usuarioId: "1", email: "ana@demo.es", nombre: "Ana", emailVerificado: true, rol: "propietario", rolNombre: "Propietario", estado: "Activa", esYo: true }],
  "/roles": [
    { codigo: "propietario", nombre: "Propietario", esSistema: true, permisos: ["factura.leer", "factura.crear"] },
    { codigo: "r1", nombre: "Contabilidad", esSistema: false, permisos: ["factura.leer"] },
  ],
  "/permisos": [
    { codigo: "factura.leer", nombre: "Ver facturas", grupo: "Ventas" },
    { codigo: "factura.crear", nombre: "Crear facturas", grupo: "Ventas" },
  ],
};

function montar(Componente: () => React.JSX.Element) {
  return render(
    <ProveedorToast>
      <Componente />
    </ProveedorToast>,
  );
}

describe("Administración: usuarios y roles", () => {
  beforeEach(() => {
    get.mockReset();
    get.mockImplementation((ruta: string) => Promise.resolve(DATOS[ruta] ?? []));
  });

  it("Usuarios lista los miembros y marca al propio usuario", async () => {
    montar(Usuarios);
    expect(await screen.findByText("Ana")).toBeInTheDocument();
    expect(screen.getByText("Tú")).toBeInTheDocument();
  });

  it("Roles distingue sistema y personalizado y abre el editor con sus permisos", async () => {
    montar(Roles);
    expect(await screen.findByText("Contabilidad")).toBeInTheDocument();
    expect(screen.getByText("Personalizado")).toBeInTheDocument();
    // Abrir el rol personalizado muestra los permisos agrupados.
    fireEvent.click(screen.getByText("Contabilidad"));
    expect(await screen.findByText("Ventas")).toBeInTheDocument();
    expect(screen.getByText("Ver facturas")).toBeInTheDocument();
  });
});
