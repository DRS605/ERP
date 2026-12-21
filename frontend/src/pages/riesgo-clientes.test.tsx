import { describe, it, expect, vi, beforeEach } from "vitest";
import { render, screen, fireEvent, waitFor, within } from "@testing-library/react";
import { MemoryRouter, Route, Routes, useLocation } from "react-router-dom";
import { eur as eurConEspacioDuro } from "../lib/format";
import { consultaRiesgo, filtrosRiesgoIniciales, numeroDeCampo, type InformeRiesgoClientes, type LineaInformeRiesgo } from "../lib/riesgoClientes";

const { get, archivo } = vi.hoisted(() => ({ get: vi.fn(), archivo: vi.fn() }));
vi.mock("../lib/cliente", () => ({ api: { get, archivo } }));

import { RiesgoClientes } from "./RiesgoClientes";

// T7e2b: informe de riesgo de clientes con filtros, agrupación, impreso y exportación.

const eur = (n: number) => eurConEspacioDuro(n).replace(/\s/g, " ");

const linea = (l: Partial<LineaInformeRiesgo> & Pick<LineaInformeRiesgo, "clienteId" | "nombre">): LineaInformeRiesgo => ({
  codigo: null, poblacion: null, comercialId: null, comercial: null, zonaId: null, zona: null, tipo: null, activo: true, limite: null, avalVigente: 0,
  vencido: 0, diasVencido: 0, porVencer: 0, abonosPendientes: 0, carteraInicial: 0, servidoSinFacturar: 0, pedidoSinServir: 0, riesgo: 0,
  disponible: null, porcentajeConsumido: null, descubierto: 0, estado: "SinLimite", bloqueo: null, motivoBloqueo: null, ...l,
});

const BETA = linea({
  clienteId: "c2", codigo: "2", nombre: "Beta Distribución SL", comercialId: "co1", comercial: "Ana Vega", limite: 100, porVencer: 242, riesgo: 242,
  disponible: -142, porcentajeConsumido: 242, descubierto: 242, estado: "Superado",
});
const ALFA = linea({
  clienteId: "c1", codigo: "1", nombre: "Alfa Hostelería SL", comercialId: "co1", comercial: "Ana Vega", zonaId: "z1", zona: "Ruta Norte", tipo: "Hostelería",
  limite: 1000, vencido: 121, diasVencido: 30, riesgo: 121, disponible: 879, porcentajeConsumido: 12.1, descubierto: 121, estado: "Holgado",
  bloqueo: "Aviso", motivoBloqueo: "Revisar el riesgo",
});
const GAMMA = linea({ clienteId: "c3", codigo: "3", nombre: "Gamma Talleres SA", porVencer: 60.5, riesgo: 60.5, descubierto: 60.5 });

const totales = (lineas: LineaInformeRiesgo[]) => ({
  clientes: lineas.length,
  limite: lineas.reduce((s, l) => s + (l.limite ?? 0), 0),
  avalVigente: 0,
  vencido: lineas.reduce((s, l) => s + l.vencido, 0),
  porVencer: lineas.reduce((s, l) => s + l.porVencer, 0),
  servidoSinFacturar: 0,
  pedidoSinServir: 0,
  riesgo: lineas.reduce((s, l) => s + l.riesgo, 0),
  descubierto: lineas.reduce((s, l) => s + l.descubierto, 0),
  superados: lineas.filter((l) => l.estado === "Superado").length,
  cercaDelLimite: 0,
  conVencido: lineas.filter((l) => l.vencido > 0).length,
  bloqueados: lineas.filter((l) => l.bloqueo).length,
});

const SIN_AGRUPAR: InformeRiesgoClientes = {
  aLaFecha: "2026-12-21", incluyeServidoSinFacturar: false, incluyePedidosSinServir: false, agrupacion: "Ninguna", filtros: [],
  grupos: [{ clave: "todos", nombre: "Todos los clientes", clientes: [BETA, ALFA, GAMMA], totales: totales([BETA, ALFA, GAMMA]) }],
  totales: totales([BETA, ALFA, GAMMA]),
};

const POR_COMERCIAL: InformeRiesgoClientes = {
  ...SIN_AGRUPAR,
  agrupacion: "Comercial",
  grupos: [
    { clave: "co1", nombre: "Ana Vega", clientes: [BETA, ALFA], totales: totales([BETA, ALFA]) },
    { clave: "sin", nombre: "Sin comercial", clientes: [GAMMA], totales: totales([GAMMA]) },
  ],
};

function responder(ruta: string) {
  if (ruta === "/comerciales") return Promise.resolve([{ id: "co1", nombre: "Ana Vega", activo: true }, { id: "co2", nombre: "Luis Pardo", activo: false }]);
  if (ruta === "/zonas-reparto") return Promise.resolve([{ id: "z1", nombre: "Ruta Norte", activa: true }]);
  if (ruta === "/tipos-tercero")
    return Promise.resolve([
      { id: "t1", nombre: "Hostelería", ambito: "Cliente", activo: true },
      { id: "t2", nombre: "Suministros", ambito: "Proveedor", activo: true },
    ]);
  if (ruta.startsWith("/informes/riesgo-clientes")) return Promise.resolve(ruta.includes("agrupar=Comercial") ? POR_COMERCIAL : SIN_AGRUPAR);
  return Promise.reject(new Error(`ruta inesperada ${ruta}`));
}

function Destino() {
  const loc = useLocation();
  return <p>Destino {loc.pathname + loc.search}</p>;
}

function pintar() {
  return render(
    <MemoryRouter initialEntries={["/riesgo-clientes"]}>
      <Routes>
        <Route path="/riesgo-clientes" element={<RiesgoClientes />} />
        <Route path="/clientes/:id" element={<Destino />} />
      </Routes>
    </MemoryRouter>,
  );
}

const ultimaConsulta = () => {
  const llamadas = get.mock.calls.map((c) => String(c[0])).filter((r) => r.startsWith("/informes/riesgo-clientes"));
  return llamadas[llamadas.length - 1];
};

let pdf: Blob;
beforeEach(() => {
  get.mockReset();
  archivo.mockReset();
  get.mockImplementation(responder);
  pdf = new Blob(["%PDF-1.4"], { type: "application/pdf" });
  archivo.mockResolvedValue(pdf);
  URL.createObjectURL = vi.fn(() => "blob:riesgo");
  URL.revokeObjectURL = vi.fn();
});

describe("Informe de riesgo de clientes", () => {
  it("muestra las cifras y una fila por cliente con su vencido, consumo, estado y bloqueo", async () => {
    pintar();

    const tabla = await screen.findByRole("table", { name: "Riesgo de clientes" });
    const cifras = screen.getByLabelText("Cifras del informe");
    expect(within(cifras).getByText("Clientes").closest(".cifra-riesgo")?.textContent).toContain("3");
    expect(within(cifras).getByText(eur(423.5))).toBeTruthy();
    expect(within(cifras).getByText("Límite superado").closest(".cifra-riesgo")?.textContent).toContain("1");

    const filas = within(tabla).getAllByRole("row");
    // Cabecera, tres clientes y el total: sin agrupar no hay filas de grupo ni subtotales.
    expect(filas).toHaveLength(5);
    expect(within(tabla).queryByRole("columnheader", { name: /Sin facturar/ })).toBeNull();
    expect(within(tabla).getByRole("columnheader", { name: "Cliente / comercial · zona" })).toBeTruthy();

    const alfa = within(tabla).getByRole("button", { name: "Abrir la situación de Alfa Hostelería SL" }).closest("tr") as HTMLElement;
    expect(within(alfa).getByText("Ana Vega · Ruta Norte")).toBeTruthy();
    expect(within(alfa).getByText("30 d")).toBeTruthy();
    expect(within(alfa).getByText("12,1 %")).toBeTruthy();
    expect(within(alfa).getByText("Aviso").getAttribute("title")).toBe("Revisar el riesgo");
    const beta = within(tabla).getByRole("button", { name: "Abrir la situación de Beta Distribución SL" }).closest("tr") as HTMLElement;
    expect(within(beta).getByText("Límite superado")).toBeTruthy();
    expect(within(beta).getByText(eur(-142))).toBeTruthy();
    const gamma = within(tabla).getByRole("button", { name: "Abrir la situación de Gamma Talleres SA" }).closest("tr") as HTMLElement;
    // Sin límite lo dice la columna Límite; el estado queda en blanco, como en el impreso.
    expect(within(gamma).getAllByText("Sin límite")).toHaveLength(1);
    expect(within(gamma).getByText("Sin comercial · Sin zona")).toBeTruthy();
    expect(filas[4].textContent).toContain("Total · 3 clientes");
    expect(filas[4].textContent).toContain("1 superado");
  });

  it("pide el informe con los filtros elegidos y solo ofrece tipos de cliente", async () => {
    pintar();
    await screen.findByRole("table", { name: "Riesgo de clientes" });
    expect(ultimaConsulta()).toBe("/informes/riesgo-clientes");

    await waitFor(() => expect(screen.getByRole("option", { name: "Ana Vega" })).toBeTruthy());
    expect(screen.getByRole("option", { name: "Luis Pardo (baja)" })).toBeTruthy();
    expect(screen.queryByRole("option", { name: "Suministros" })).toBeNull();

    fireEvent.change(screen.getByLabelText("Comercial"), { target: { value: "co1" } });
    fireEvent.change(screen.getByLabelText("Zona de reparto"), { target: { value: "sin" } });
    fireEvent.change(screen.getByLabelText("Tipo de cliente"), { target: { value: "Hostelería" } });
    fireEvent.click(screen.getByRole("button", { name: "Límite superado" }));
    fireEvent.click(screen.getByRole("button", { name: "Cerca del límite" }));
    fireEvent.click(screen.getByLabelText("Con vencido"));
    fireEvent.click(screen.getByLabelText("Incluir bajas"));
    fireEvent.change(screen.getByLabelText("Riesgo desde (€)"), { target: { value: "1.500,50" } });
    fireEvent.change(screen.getByLabelText("Vencido desde (días)"), { target: { value: "30" } });
    fireEvent.change(screen.getByLabelText("Ordenar por"), { target: { value: "Vencido" } });

    await waitFor(() =>
      expect(ultimaConsulta()).toBe(
        "/informes/riesgo-clientes?comercial=co1&zona=sin&tipo=Hosteler%C3%ADa&estados=Superado%2CCercaDelLimite&soloVencido=true&bajas=true"
          + "&riesgoMinimo=1500.5&diasMinimo=30&orden=Vencido",
      ),
    );
    expect(screen.getByRole("button", { name: "Límite superado" }).getAttribute("aria-pressed")).toBe("true");

    fireEvent.click(screen.getByRole("button", { name: "Quitar filtros" }));
    await waitFor(() => expect(ultimaConsulta()).toBe("/informes/riesgo-clientes?orden=Vencido"));
    expect(screen.queryByRole("button", { name: "Quitar filtros" })).toBeNull();
  });

  it("agrupa con una fila de cabecera y otra de subtotal por grupo y sin la columna del agrupador", async () => {
    pintar();
    await screen.findByRole("table", { name: "Riesgo de clientes" });

    fireEvent.change(screen.getByLabelText("Agrupar por"), { target: { value: "Comercial" } });

    const ana = await screen.findByRole("rowgroup", { name: "Ana Vega" });
    const tabla = screen.getByRole("table", { name: "Riesgo de clientes" });
    expect(within(tabla).getByRole("columnheader", { name: "Cliente / zona" })).toBeTruthy();
    expect(within(ana).getByRole("rowheader").textContent).toBe("Ana Vega 2 clientes");
    const filasAna = within(ana).getAllByRole("row");
    const subtotal = filasAna[filasAna.length - 1];
    expect(subtotal.textContent).toContain("Total Ana Vega");
    expect(subtotal.textContent).toContain(eurConEspacioDuro(363));
    expect(within(screen.getByRole("rowgroup", { name: "Sin comercial" })).getByText("Gamma Talleres SA")).toBeTruthy();
  });

  it("abre la ficha del cliente en su pestaña Situación", async () => {
    pintar();
    fireEvent.click(await screen.findByRole("button", { name: "Abrir la situación de Alfa Hostelería SL" }));
    expect(await screen.findByText("Destino /clientes/c1?pestana=situacion")).toBeTruthy();
  });

  it("imprime y exporta con los mismos filtros", async () => {
    const clic = vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(() => {});
    pintar();
    await screen.findByRole("table", { name: "Riesgo de clientes" });
    fireEvent.click(screen.getByLabelText("Con vencido"));
    await waitFor(() => expect(ultimaConsulta()).toBe("/informes/riesgo-clientes?soloVencido=true"));

    fireEvent.click(screen.getByRole("button", { name: "Imprimir" }));
    await waitFor(() => expect(clic).toHaveBeenCalledTimes(1));
    expect(archivo).toHaveBeenLastCalledWith("/informes/riesgo-clientes/pdf?soloVencido=true");
    expect((clic.mock.contexts[0] as HTMLAnchorElement).download).toBe("riesgo-clientes-20261221.pdf");

    await waitFor(() => expect(screen.getByRole("button", { name: "Exportar CSV" })).toHaveProperty("disabled", false));
    fireEvent.click(screen.getByRole("button", { name: "Exportar CSV" }));
    await waitFor(() => expect(clic).toHaveBeenCalledTimes(2));
    expect(archivo).toHaveBeenLastCalledWith("/informes/riesgo-clientes/csv?soloVencido=true");
    expect((clic.mock.contexts[1] as HTMLAnchorElement).download).toBe("riesgo-clientes-20261221.csv");
    clic.mockRestore();
  });

  it("no pide el informe con un importe mínimo que no es un número y lo avisa", async () => {
    pintar();
    await screen.findByRole("table", { name: "Riesgo de clientes" });
    const antes = get.mock.calls.length;

    fireEvent.change(screen.getByLabelText("Riesgo desde (€)"), { target: { value: "mil" } });

    expect(await screen.findByText("El riesgo y los días tienen que ser números positivos.")).toBeTruthy();
    expect(screen.getByLabelText("Riesgo desde (€)").getAttribute("aria-invalid")).toBe("true");
    expect(screen.getByRole("button", { name: "Imprimir" })).toHaveProperty("disabled", true);
    expect(get.mock.calls.length).toBe(antes);
  });

  it("dice que ningún cliente cumple los filtros", async () => {
    get.mockImplementation((ruta: string) =>
      ruta.startsWith("/informes/riesgo-clientes")
        ? Promise.resolve({ ...SIN_AGRUPAR, filtros: ["Con vencido"], grupos: [{ clave: "todos", nombre: "Todos los clientes", clientes: [], totales: totales([]) }], totales: totales([]) })
        : responder(ruta),
    );
    pintar();
    expect(await screen.findByText("Ningún cliente cumple los filtros.")).toBeTruthy();
    expect(screen.queryByRole("table", { name: "Riesgo de clientes" })).toBeNull();
  });
});

describe("Consulta del informe de riesgo", () => {
  it("solo lleva lo que se ha cambiado", () => {
    expect(consultaRiesgo(filtrosRiesgoIniciales())).toBe("");
    expect(consultaRiesgo({ ...filtrosRiesgoIniciales(), agrupar: "Zona", riesgoMinimo: "0", diasMinimo: "7,9" })).toBe("?diasMinimo=7&agrupar=Zona");
  });

  it("lee los importes con coma decimal y puntos de miles", () => {
    expect(numeroDeCampo("1.500,50")).toBe(1500.5);
    expect(numeroDeCampo("1500.5")).toBe(1500.5);
    expect(numeroDeCampo(" ")).toBeNull();
    expect(numeroDeCampo("mil")).toBeNull();
  });
});
