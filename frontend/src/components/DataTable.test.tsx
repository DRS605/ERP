import { describe, it, expect, vi, afterEach } from "vitest";
import { render, screen, fireEvent, within } from "@testing-library/react";
import { act, type ReactNode } from "react";
import { DataTable, useTabla, type Columna } from "./DataTable";
import { eur } from "../lib/format";

interface Fila {
  id: string;
  nombre: string;
}
const columnas: Columna<Fila>[] = [{ clave: "nombre", titulo: "Nombre", render: (f) => f.nombre }];

interface Factura {
  id: string;
  numero: string;
  cliente: string;
  fecha: string;
  estado: string;
  total: number;
}
const fecha = (iso: string) => iso.split("-").reverse().join("/");
const columnasFacturas: Columna<Factura>[] = [
  { clave: "num", titulo: "Número", render: (f) => <strong className="mono">{f.numero}</strong> },
  { clave: "cliente", titulo: "Cliente", render: (f) => f.cliente },
  { clave: "fecha", titulo: "Emisión", render: (f) => fecha(f.fecha) },
  { clave: "estado", titulo: "Estado", filtro: "opciones", render: (f) => <span className="pill">{f.estado}</span> },
  { clave: "total", titulo: "Total", numerica: true, render: (f) => <strong>{eur(f.total)}</strong>, suma: (t) => eur(t) },
  { clave: "acc", titulo: "", render: () => <button type="button">PDF</button> },
];
const facturas: Factura[] = [
  { id: "1", numero: "F-9", cliente: "Ánfora SL", fecha: "2026-03-15", estado: "Emitida", total: 1210 },
  { id: "2", numero: "F-10", cliente: "Bodegas Sur", fecha: "2026-02-01", estado: "Cobrada", total: 300.5 },
  { id: "3", numero: "F-100", cliente: "agrícola Norte", fecha: "2026-03-02", estado: "Emitida", total: 50 },
];

const nombresDeFilas = () =>
  screen
    .getAllByRole("row")
    .filter((r) => r.classList.contains("fila"))
    .map((r) => within(r).getAllByRole("cell")[0].textContent);

interface Opciones {
  onFila?: (f: Factura) => void;
  vistaRapida?: (f: Factura) => ReactNode;
  etiquetaFila?: (f: Factura) => string;
  sinHerramientas?: boolean;
}

function Facturas(props: Opciones) {
  return <DataTable columnas={columnasFacturas} filas={facturas} claveFila={(f) => f.id} nombres={["factura", "facturas"]} {...props} />;
}

afterEach(() => vi.restoreAllMocks());

describe("DataTable", () => {
  it("muestra el mensaje de vacío sin filas y sin barra de herramientas", () => {
    render(<DataTable columnas={columnas} filas={[]} claveFila={(f) => f.id} vacio="Nada aquí" />);
    expect(screen.getByText("Nada aquí")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Filtrar" })).not.toBeInTheDocument();
  });

  it("renderiza las filas y responde al clic", () => {
    const onFila = vi.fn();
    render(
      <DataTable
        columnas={columnas}
        filas={[
          { id: "1", nombre: "Ana" },
          { id: "2", nombre: "Luis" },
        ]}
        claveFila={(f) => f.id}
        onFila={onFila}
      />,
    );
    expect(screen.getByText("Ana")).toBeInTheDocument();
    fireEvent.click(screen.getByText("Luis"));
    expect(onFila).toHaveBeenCalledWith({ id: "2", nombre: "Luis" });
    expect(screen.getByText("2 registros")).toBeInTheDocument();
  });

  it("ordena al pulsar la cabecera: de menor a mayor, de mayor a menor y como llega", () => {
    render(<Facturas />);
    const cabecera = screen.getByRole("columnheader", { name: /Total/ });
    const boton = within(cabecera).getByRole("button");
    expect(nombresDeFilas()).toEqual(["F-9", "F-10", "F-100"]);

    fireEvent.click(boton);
    expect(cabecera).toHaveAttribute("aria-sort", "ascending");
    expect(nombresDeFilas()).toEqual(["F-100", "F-10", "F-9"]);

    fireEvent.click(boton);
    expect(cabecera).toHaveAttribute("aria-sort", "descending");
    expect(nombresDeFilas()).toEqual(["F-9", "F-10", "F-100"]);

    fireEvent.click(boton);
    expect(cabecera).not.toHaveAttribute("aria-sort");

    // Textos sin mayúsculas ni tildes y números dentro del texto en su orden natural; fechas como fechas.
    fireEvent.click(within(screen.getByRole("columnheader", { name: /Cliente/ })).getByRole("button"));
    expect(nombresDeFilas()).toEqual(["F-100", "F-9", "F-10"]);
    fireEvent.click(within(screen.getByRole("columnheader", { name: /Número/ })).getByRole("button"));
    expect(nombresDeFilas()).toEqual(["F-9", "F-10", "F-100"]);
    fireEvent.click(within(screen.getByRole("columnheader", { name: /Emisión/ })).getByRole("button"));
    expect(nombresDeFilas()).toEqual(["F-10", "F-100", "F-9"]);
    // La columna de botones no ordena.
    expect(screen.getAllByRole("columnheader")[5].querySelector("button")).toBeNull();
  });

  it("filtra por columna: texto, importes, fechas y estado, con recuento y totales de lo que se ve", () => {
    render(<Facturas />);
    expect(screen.getByText("3 facturas")).toBeInTheDocument();
    expect(screen.getByText("Totales")).toBeInTheDocument();
    expect(screen.getByText("1.560,50 €")).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Filtrar" }));
    expect(screen.getByRole("button", { name: "Filtrar" })).toHaveAttribute("aria-pressed", "true");
    // La columna de botones no tiene filtro.
    expect(screen.queryByLabelText("Filtrar ")).not.toBeInTheDocument();

    fireEvent.change(screen.getByLabelText("Filtrar Cliente"), { target: { value: "AGRICOLA" } });
    expect(nombresDeFilas()).toEqual(["F-100"]);
    expect(screen.getByText("1 de 3 facturas")).toBeInTheDocument();
    fireEvent.change(screen.getByLabelText("Filtrar Cliente"), { target: { value: "" } });

    fireEvent.change(screen.getByLabelText("Filtrar Total"), { target: { value: "> 100" } });
    expect(nombresDeFilas()).toEqual(["F-9", "F-10"]);
    expect(screen.getByText("1.510,50 €")).toBeInTheDocument();

    fireEvent.change(screen.getByLabelText("Filtrar Emisión"), { target: { value: "03/2026" } });
    expect(nombresDeFilas()).toEqual(["F-9"]);

    fireEvent.click(screen.getByRole("button", { name: "Quitar filtros" }));
    expect(nombresDeFilas()).toEqual(["F-9", "F-10", "F-100"]);
    expect(screen.queryByRole("button", { name: "Quitar filtros" })).not.toBeInTheDocument();

    const estado = screen.getByLabelText("Filtrar Estado");
    expect(within(estado).getAllByRole("option").map((o) => o.textContent)).toEqual(["Todos", "Cobrada", "Emitida"]);
    fireEvent.change(estado, { target: { value: "Cobrada" } });
    expect(nombresDeFilas()).toEqual(["F-10"]);

    // Al recoger la fila de filtros se quitan.
    fireEvent.click(screen.getByRole("button", { name: "Filtrar" }));
    expect(screen.queryByLabelText("Filtrar Estado")).not.toBeInTheDocument();
    expect(nombresDeFilas()).toEqual(["F-9", "F-10", "F-100"]);
  });

  it("un filtro que no se entiende se marca y no filtra; si no queda nada, lo dice", () => {
    render(<Facturas />);
    fireEvent.click(screen.getByRole("button", { name: "Filtrar" }));
    fireEvent.change(screen.getByLabelText("Filtrar Total"), { target: { value: "mucho" } });
    expect(screen.getByLabelText("Filtrar Total")).toHaveAttribute("aria-invalid", "true");
    expect(nombresDeFilas()).toHaveLength(3);
    fireEvent.change(screen.getByLabelText("Filtrar Total"), { target: { value: "> 5000" } });
    expect(screen.getByLabelText("Filtrar Total")).not.toHaveAttribute("aria-invalid");
    expect(screen.getByText("Nada coincide con los filtros.")).toBeInTheDocument();
    expect(screen.queryByText("Totales")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Exportar" })).toBeDisabled();
  });

  it("exporta a CSV lo que se ve, en su orden, sin la columna de botones", async () => {
    let blob: Blob | null = null;
    const crear = vi.fn((b: Blob) => {
      blob = b;
      return "blob:prueba";
    });
    Object.assign(URL, { createObjectURL: crear, revokeObjectURL: vi.fn() });
    const clic = vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(() => {});
    render(<Facturas />);
    fireEvent.click(screen.getByRole("button", { name: "Filtrar" }));
    fireEvent.change(screen.getByLabelText("Filtrar Estado"), { target: { value: "Emitida" } });
    fireEvent.click(within(screen.getByRole("columnheader", { name: /Total/ })).getByRole("button"));
    fireEvent.click(screen.getByRole("button", { name: "Exportar" }));
    expect(clic).toHaveBeenCalled();
    expect(blob).not.toBeNull();
    const texto = await new Promise<string>((ok) => {
      const lector = new FileReader();
      lector.onload = () => ok(String(lector.result));
      lector.readAsText(blob!);
    });
    expect(texto.replace(/^\ufeff/, "")).toBe("Número;Cliente;Emisión;Estado;Total\r\nF-100;agrícola Norte;02/03/2026;Emitida;50\r\nF-9;Ánfora SL;15/03/2026;Emitida;1210");
  });

  it("se maneja con el teclado: flechas, Inicio, Fin e Intro abre", () => {
    const onFila = vi.fn();
    render(<Facturas onFila={onFila} />);
    const filas = screen.getAllByRole("row").filter((r) => r.classList.contains("fila"));
    expect(filas.map((f) => f.tabIndex)).toEqual([0, -1, -1]);
    act(() => filas[0].focus());
    fireEvent.keyDown(filas[0], { key: "ArrowDown" });
    expect(document.activeElement).toBe(filas[1]);
    fireEvent.keyDown(filas[1], { key: "End" });
    expect(document.activeElement).toBe(filas[2]);
    fireEvent.keyDown(filas[2], { key: "ArrowDown" });
    expect(document.activeElement).toBe(filas[2]);
    fireEvent.keyDown(filas[2], { key: "Home" });
    expect(document.activeElement).toBe(filas[0]);
    fireEvent.keyDown(filas[0], { key: "ArrowDown" });
    fireEvent.keyDown(filas[1], { key: "Enter" });
    expect(onFila).toHaveBeenCalledWith(facturas[1]);
    expect(filas.map((f) => f.tabIndex)).toEqual([-1, 0, -1]);
  });

  it("vista rápida: el clic la abre, las flechas la mueven, Escape la cierra y el doble clic o «Abrir ficha» abren la ficha", () => {
    const onFila = vi.fn();
    render(<Facturas onFila={onFila} vistaRapida={(f) => <p>Pendiente de {f.cliente}</p>} etiquetaFila={(f) => f.numero} />);
    fireEvent.click(screen.getByText("F-10"));
    expect(onFila).not.toHaveBeenCalled();
    const panel = screen.getByRole("complementary", { name: "Vista rápida · F-10" });
    expect(within(panel).getByText("Pendiente de Bodegas Sur")).toBeInTheDocument();

    const filas = screen.getAllByRole("row").filter((r) => r.classList.contains("fila"));
    expect(filas[1]).toHaveClass("seleccionada");
    act(() => filas[1].focus());
    fireEvent.keyDown(filas[1], { key: "ArrowDown" });
    expect(screen.getByRole("complementary", { name: "Vista rápida · F-100" })).toBeInTheDocument();

    fireEvent.click(within(screen.getByRole("complementary")).getByRole("button", { name: "Abrir ficha" }));
    expect(onFila).toHaveBeenLastCalledWith(facturas[2]);

    fireEvent.keyDown(filas[2], { key: "Escape" });
    expect(screen.queryByRole("complementary")).not.toBeInTheDocument();
    expect(document.activeElement).toBe(filas[2]);

    fireEvent.keyDown(filas[2], { key: " " });
    expect(screen.getByRole("complementary", { name: "Vista rápida · F-100" })).toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "Cerrar vista rápida" }));
    expect(screen.queryByRole("complementary")).not.toBeInTheDocument();

    fireEvent.doubleClick(screen.getByText("F-9"));
    expect(onFila).toHaveBeenLastCalledWith(facturas[0]);
  });

  it("con useTabla la página conoce las filas tal como se ven", () => {
    function Pagina() {
      const tabla = useTabla(columnasFacturas, facturas);
      return (
        <>
          <output>{tabla.visibles.map((f) => f.numero).join(",")}</output>
          <DataTable tabla={tabla} claveFila={(f) => f.id} />
        </>
      );
    }
    render(<Pagina />);
    fireEvent.click(within(screen.getByRole("columnheader", { name: /Total/ })).getByRole("button"));
    expect(screen.getByRole("status").textContent).toBe("F-100,F-10,F-9");
    fireEvent.click(screen.getByRole("button", { name: "Filtrar" }));
    fireEvent.change(screen.getByLabelText("Filtrar Total"), { target: { value: "<= 300,5" } });
    expect(screen.getByRole("status").textContent).toBe("F-100,F-10");
  });

  it("sin herramientas no muestra la barra, pero ordena", () => {
    render(<Facturas sinHerramientas />);
    expect(screen.queryByRole("button", { name: "Filtrar" })).not.toBeInTheDocument();
    fireEvent.click(within(screen.getByRole("columnheader", { name: /Total/ })).getByRole("button"));
    expect(nombresDeFilas()).toEqual(["F-100", "F-10", "F-9"]);
  });
});
