import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent } from "@testing-library/react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del } }));

import { Contabilidad } from "./Contabilidad";

const DIARIO = [{ id: "a1", ejercicio: 2026, numero: 1, fecha: "2026-01-02", concepto: "Apertura", origen: "Manual", total: 1000, apuntes: [{ id: "p1", cuentaCodigo: "572000", concepto: null, debe: 1000, haber: 0 }, { id: "p2", cuentaCodigo: "100000", concepto: null, debe: 0, haber: 1000 }] }];
const CUENTAS = [{ id: "c1", codigo: "572000", nombre: "Bancos", grupo: 5 }, { id: "c2", codigo: "700000", nombre: "Ventas", grupo: 7 }];

function respuesta(ruta: string) {
  if (ruta === "/contabilidad/diario") return Promise.resolve(DIARIO);
  if (ruta === "/contabilidad/cuentas") return Promise.resolve(CUENTAS);
  return Promise.resolve([]);
}
function montar() {
  return render(<ProveedorToast><Contabilidad /></ProveedorToast>);
}

describe("Contabilidad", () => {
  beforeEach(() => { get.mockReset(); post.mockReset(); get.mockImplementation(respuesta); });

  it("muestra el diario y abre el asiento con sus apuntes", async () => {
    montar();
    expect(await screen.findByText("Apertura")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Apertura"));
    expect(await screen.findByText("572000")).toBeInTheDocument();
    expect(screen.getByText("100000")).toBeInTheDocument();
  });

  it("el nuevo asiento marca cuadre/descuadre en vivo", async () => {
    montar();
    await screen.findByText("Apertura");
    fireEvent.click(screen.getByText("+ Nuevo asiento"));
    const debe = screen.getAllByRole("spinbutton");
    // Pon 100 en el primer Debe → descuadre.
    fireEvent.change(debe[0], { target: { value: "100" } });
    expect(screen.getByText("Descuadre")).toBeInTheDocument();
    // Pon 100 en el primer Haber de la segunda línea → cuadra.
    fireEvent.change(debe[3], { target: { value: "100" } });
    expect(screen.getByText("Cuadrado")).toBeInTheDocument();
  });

  it("cambia a la pestaña de plan de cuentas", async () => {
    montar();
    await screen.findByText("Apertura");
    fireEvent.click(screen.getByText("Plan de cuentas"));
    expect(await screen.findByText("Bancos")).toBeInTheDocument();
  });
});
