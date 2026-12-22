import { describe, it, expect, vi, beforeEach } from "vitest";
import { act, render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { MemoryRouter, useLocation } from "react-router-dom";
import type { RouteObject } from "react-router-dom";
import { useState } from "react";
import { ProveedorToast } from "../lib/toast";

const { get, post, put, del, archivo } = vi.hoisted(() => ({ get: vi.fn(), post: vi.fn(), put: vi.fn(), del: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, post, put, del, archivo } }));
vi.mock("../lib/auth", () => ({
  useAuth: () => ({
    usuario: { id: "u1", nombre: "Ana Pérez", email: "ana@map.es" },
    empresa: { id: "e1", nif: "B12345678", razonSocial: "Map Technology SL" },
    autenticado: true,
    salir: vi.fn(),
  }),
}));

import { Shell } from "./Shell";
import { Clientes } from "../pages/Clientes";
import { anioActual } from "../lib/hoy";

// UI-1b: marco estilo B (carril por áreas, submenú en grupos, pestañas de trabajo que conservan la pantalla,
// Ctrl K, barra de estado) y fichas a página completa con su propia dirección.
const CLIENTE = {
  id: "c1", codigo: "12", nombre: "Mercados Levante SA", nombreComercial: "Plataforma Norte", nifFiscal: "A58818501", nifIva: null,
  email: null, calle: "Av. del Puerto 1", codigoPostal: "46024", poblacion: "Valencia", provincia: "Valencia", pais: "ES",
  porcentajeIrpfDefecto: 0, activo: true, recargoEquivalencia: false, sujetoId: "s1", esPotencial: false,
};
const OTRO = { ...CLIENTE, id: "c2", codigo: "13", nombre: "Bar La Plaza", nombreComercial: null, nifFiscal: "77889900D", sujetoId: "s2" };

function respuesta(ruta: string) {
  if (ruta === "/avisos/no-leidos") return Promise.resolve({ total: 2 });
  if (ruta === "/empresas/actual") return Promise.resolve({ modalidadFacturacion: "Verifactu" });
  if (ruta === "/clientes") return Promise.resolve([CLIENTE, OTRO]);
  if (ruta === "/clientes/c1") return Promise.resolve(CLIENTE);
  if (ruta === "/clientes/zz") return Promise.reject(new Error("No existe el cliente."));
  if (ruta.endsWith("/siguiente-codigo")) return Promise.resolve({ codigo: "14" });
  if (ruta === "/clientes/riesgos") return Promise.resolve({ clientes: [] });
  return Promise.resolve([]);
}

/** Pantalla de prueba con un dato que se escribe: sirve para ver que la pestaña la conserva. */
function Notas() {
  const [texto, setTexto] = useState("");
  return (
    <div>
      <h1>Facturas de prueba</h1>
      <label>
        Nota
        <input value={texto} onChange={(e) => setTexto(e.target.value)} />
      </label>
    </div>
  );
}

const RUTAS: RouteObject[] = [
  { path: "/inicio", element: <h1>Panel del día</h1> },
  { path: "/avisos", element: <h1>Avisos</h1> },
  { path: "/facturas", element: <Notas /> },
  { path: "/clientes/:id?", element: <Clientes /> },
];

function Ubicacion() {
  const { pathname, search } = useLocation();
  return <output data-testid="ubicacion">{pathname + search}</output>;
}

function montar(inicial = "/inicio") {
  return render(
    <MemoryRouter initialEntries={[inicial]}>
      <ProveedorToast>
        <Shell rutas={RUTAS} />
        <Ubicacion />
      </ProveedorToast>
    </MemoryRouter>,
  );
}

const ubicacion = () => screen.getByTestId("ubicacion").textContent;
const pestanasTrabajo = () => within(screen.getByRole("tablist", { name: "Pestañas de trabajo" }));

beforeEach(() => {
  sessionStorage.clear();
  get.mockReset();
  get.mockImplementation(respuesta);
});

describe("Marco por áreas", () => {
  it("el carril muestra las áreas y cada una su submenú en grupos; el submenú lleva a la pantalla", async () => {
    montar();
    const carril = within(screen.getByRole("navigation", { name: "Áreas" }));
    for (const area of ["Inicio", "Ventas", "Compras", "Almacén", "Tesorería", "Contab.", "Impuestos", "Informes", "Maestros", "Ajustes"])
      expect(carril.getByRole("button", { name: area })).toBeInTheDocument();
    expect(carril.getByRole("button", { name: "Inicio" })).toHaveAttribute("aria-current", "true");

    fireEvent.click(carril.getByRole("button", { name: "Ventas" }));
    const submenu = within(screen.getByRole("navigation", { name: "Ventas" }));
    for (const grupo of ["Documentos", "Maestros", "Análisis"]) expect(submenu.getByText(grupo)).toBeInTheDocument();
    fireEvent.click(submenu.getByRole("link", { name: "Clientes" }));
    expect(ubicacion()).toBe("/clientes");
    expect(await screen.findByRole("heading", { name: "Clientes" })).toBeInTheDocument();
    expect(submenu.getByRole("link", { name: "Clientes" })).toHaveAttribute("aria-current", "page");
  });

  it("una dirección que no es de ninguna pantalla lleva al panel", async () => {
    montar("/no-existe");
    await waitFor(() => expect(ubicacion()).toBe("/inicio"));
    expect(screen.getByRole("heading", { name: "Panel del día" })).toBeInTheDocument();
  });

  it("la barra de estado muestra empresa, ejercicio, modalidad y conexión; avisos sin leer en la barra", async () => {
    montar();
    const estado = within(screen.getByRole("contentinfo"));
    expect(estado.getByText("Map Technology SL")).toBeInTheDocument();
    expect(estado.getByText(`Ejercicio ${anioActual()}`)).toBeInTheDocument();
    expect(await estado.findByText("VERI*FACTU")).toBeInTheDocument();
    expect(estado.getByText("Conectado")).toBeInTheDocument();
    expect(await screen.findByRole("link", { name: "Avisos: 2 sin leer" })).toBeInTheDocument();
    act(() => {
      window.dispatchEvent(new Event("offline"));
    });
    expect(estado.getByText("Sin conexión")).toBeInTheDocument();
  });
});

describe("Ir a (Ctrl K)", () => {
  it("busca pantallas sin tildes y Enter lleva a la marcada", async () => {
    montar();
    fireEvent.keyDown(window, { key: "k", ctrlKey: true });
    const buscador = screen.getByRole("dialog", { name: "Ir a" });
    fireEvent.change(within(buscador).getByRole("combobox"), { target: { value: "facturas" } });
    expect(within(buscador).getAllByRole("option")[0]).toHaveTextContent("Facturas");
    fireEvent.keyDown(within(buscador).getByRole("combobox"), { key: "Enter" });
    expect(ubicacion()).toBe("/facturas");
    expect(screen.queryByRole("dialog", { name: "Ir a" })).not.toBeInTheDocument();
  });

  it("crea desde el buscador: «nuevo cliente» abre el alta a página completa", async () => {
    montar();
    fireEvent.keyDown(window, { key: "k", ctrlKey: true });
    const caja = within(screen.getByRole("dialog", { name: "Ir a" })).getByRole("combobox");
    fireEvent.change(caja, { target: { value: "nuevo cliente" } });
    fireEvent.keyDown(caja, { key: "Enter" });
    expect(ubicacion()).toBe("/clientes/nuevo");
    expect(await screen.findByRole("region", { name: "Nuevo cliente" })).toBeInTheDocument();
  });

  it("encuentra fichas por nombre o NIF y las abre", async () => {
    montar();
    fireEvent.keyDown(window, { key: "k", ctrlKey: true });
    const buscador = within(screen.getByRole("dialog", { name: "Ir a" }));
    fireEvent.change(buscador.getByRole("combobox"), { target: { value: "77889900" } });
    fireEvent.mouseDown(await buscador.findByRole("option", { name: /Bar La Plaza/ }));
    expect(ubicacion()).toBe("/clientes/c2");
    expect(await screen.findByRole("region", { name: "Bar La Plaza" })).toBeInTheDocument();
  });
});

describe("Pestañas de trabajo", () => {
  it("cada pantalla abierta es una pestaña y al volver a ella sigue como se dejó", async () => {
    montar("/facturas");
    fireEvent.change(screen.getByLabelText("Nota"), { target: { value: "Revisar la serie B" } });
    fireEvent.click(within(screen.getByRole("navigation", { name: "Áreas" })).getByRole("button", { name: "Inicio" }));
    expect(ubicacion()).toBe("/inicio");
    expect(pestanasTrabajo().getAllByRole("tab").map((t) => t.textContent)).toEqual(["Facturas", "Panel"]);
    expect(pestanasTrabajo().getByRole("tab", { name: "Panel" })).toHaveAttribute("aria-selected", "true");
    // La pantalla de Facturas sigue montada, oculta.
    expect(screen.queryByLabelText("Nota")).not.toBeVisible();

    fireEvent.click(pestanasTrabajo().getByRole("tab", { name: "Facturas" }));
    expect(ubicacion()).toBe("/facturas");
    expect(screen.getByLabelText("Nota")).toHaveValue("Revisar la serie B");
  });

  it("cerrar la pestaña que se ve pasa a la de al lado", async () => {
    montar("/facturas");
    fireEvent.click(within(screen.getByRole("navigation", { name: "Áreas" })).getByRole("button", { name: "Inicio" }));
    fireEvent.click(pestanasTrabajo().getByRole("tab", { name: "Facturas" }));
    fireEvent.click(screen.getByRole("button", { name: "Cerrar Facturas" }));
    expect(ubicacion()).toBe("/inicio");
    expect(pestanasTrabajo().getAllByRole("tab").map((t) => t.textContent)).toEqual(["Panel"]);
    expect(screen.queryByLabelText("Nota")).not.toBeInTheDocument();
  });
});

describe("Fichas a página completa con su dirección", () => {
  it("abrir un cliente cambia la dirección y rotula la pestaña; Cancelar vuelve a la lista", async () => {
    montar("/clientes");
    fireEvent.doubleClick(await screen.findByText("Bar La Plaza"));
    expect(await screen.findByRole("region", { name: "Bar La Plaza" })).toBeInTheDocument();
    expect(ubicacion()).toBe("/clientes/c2");
    await waitFor(() => expect(pestanasTrabajo().getByRole("tab", { name: "Bar La Plaza" })).toHaveAttribute("aria-selected", "true"));

    fireEvent.click(within(screen.getByRole("region", { name: "Bar La Plaza" })).getByRole("button", { name: "Cancelar" }));
    expect(ubicacion()).toBe("/clientes");
    expect(await screen.findByRole("heading", { name: "Clientes" })).toBeInTheDocument();
    expect(pestanasTrabajo().getByRole("tab", { name: "Clientes" })).toBeInTheDocument();
  });

  it("un enlace directo abre la ficha en la pestaña pedida", async () => {
    montar("/clientes/c1?pestana=notas");
    const ficha = await screen.findByRole("region", { name: "Plataforma Norte" });
    expect(within(ficha).getByRole("tab", { name: /^Notas/ })).toHaveAttribute("aria-selected", "true");
  });

  it("un cliente que no existe vuelve a la lista con el motivo", async () => {
    montar("/clientes/zz");
    expect(await screen.findByText("No existe el cliente.")).toBeInTheDocument();
    await waitFor(() => expect(ubicacion()).toBe("/clientes"));
    expect(screen.queryByRole("region")).not.toBeInTheDocument();
  });

  it("anterior/siguiente cambia también la dirección", async () => {
    montar("/clientes");
    fireEvent.doubleClick(await screen.findByText("Mercados Levante SA"));
    const ficha = await screen.findByRole("region", { name: "Plataforma Norte" });
    fireEvent.click(within(ficha).getByRole("button", { name: "Registro siguiente" }));
    expect(await screen.findByRole("region", { name: "Bar La Plaza" })).toBeInTheDocument();
    expect(ubicacion()).toBe("/clientes/c2");
  });

  it("volver a una pantalla por el menú la recupera como estaba, con la ficha abierta", async () => {
    montar("/clientes");
    fireEvent.doubleClick(await screen.findByText("Bar La Plaza"));
    await screen.findByRole("region", { name: "Bar La Plaza" });
    fireEvent.click(within(screen.getByRole("navigation", { name: "Áreas" })).getByRole("button", { name: "Inicio" }));
    expect(ubicacion()).toBe("/inicio");
    fireEvent.click(within(screen.getByRole("navigation", { name: "Áreas" })).getByRole("button", { name: "Ventas" }));
    fireEvent.click(within(screen.getByRole("navigation", { name: "Ventas" })).getByRole("link", { name: "Clientes" }));
    expect(ubicacion()).toBe("/clientes/c2");
    expect(screen.getByRole("region", { name: "Bar La Plaza" })).toBeVisible();
  });
});
