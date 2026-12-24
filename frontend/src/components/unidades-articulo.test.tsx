import { describe, it, expect } from "vitest";
import { useState } from "react";
import { render, screen, fireEvent, within } from "@testing-library/react";
import { UnidadesArticulo } from "./UnidadesArticulo";
import { formularioDe, formularioVacio, type FormularioArticulo } from "../lib/articulos";
import { ARTICULO } from "../lib/articulos.fixture";
import { UNIDADES } from "../lib/unidades.fixture";

let form: FormularioArticulo;
function Probador({ inicial, baseGuardada }: { inicial: FormularioArticulo; baseGuardada?: string }) {
  const [f, setF] = useState(inicial);
  form = f;
  return <UnidadesArticulo form={f} onForm={setF} unidades={UNIDADES} baseGuardada={baseGuardada} />;
}
const montar = (inicial: FormularioArticulo, baseGuardada?: string) => render(<Probador inicial={inicial} baseGuardada={baseGuardada} />);
const poner = (etiqueta: string, value: string) => fireEvent.change(screen.getByLabelText(etiqueta), { target: { value } });
const pulsar = (name: string | RegExp) => fireEvent.click(screen.getByRole("button", { name }));

describe("Unidades del artículo", () => {
  it("enseña cada unidad con lo que contiene y elige en cuál se compra y se vende", () => {
    montar(formularioDe(ARTICULO));
    const tabla = screen.getByRole("table", { name: "Unidades del artículo" });
    expect(within(tabla).getByText("12 ud")).toBeInTheDocument();
    expect(within(tabla).getByText("7,84")).toBeInTheDocument();
    expect(screen.getByLabelText("Unidad de compra: caja")).toBeChecked();
    expect(screen.getByLabelText("Unidad de venta: ud")).toBeChecked();
    fireEvent.click(screen.getByLabelText("Unidad de venta: caja"));
    fireEvent.click(screen.getByLabelText("Unidad de compra: ud"));
    expect(form).toMatchObject({ unidadVenta: "caja", unidadCompra: "" });
  });

  it("se transporta en lo que se vende mientras no se elija otro bulto", () => {
    montar(formularioDe(ARTICULO));
    expect(screen.getByLabelText("Unidad de bulto: ud")).toBeChecked();
    fireEvent.click(screen.getByLabelText("Unidad de venta: caja"));
    expect(screen.getByLabelText("Unidad de bulto: caja")).toBeChecked();
    fireEvent.click(screen.getByLabelText("Unidad de bulto: ud"));
    expect(form.unidadBulto).toBe("ud");
    fireEvent.click(screen.getByLabelText("Unidad de bulto: caja"));
    expect(form.unidadBulto).toBe("");
  });

  it("enseña lo que ocupa cada unidad y deja escribirlo", () => {
    montar({ ...formularioDe(ARTICULO), alto: "10", ancho: "10", fondo: "20" });
    expect(screen.getByText("Contenido: 24")).toBeInTheDocument();
    poner("Volumen de caja en dm³", "26,5");
    expect(form.unidades[0].volumen).toBe("26,5");
    expect(screen.queryByText(/Contenido/)).toBeNull();
  });

  it("añade un palé contado en cajas", () => {
    montar(formularioDe(ARTICULO));
    pulsar("+ Añadir unidad");
    // No ofrece las que ya tiene ni las de baja.
    const opciones = within(screen.getByLabelText("Unidad 2")).getAllByRole("option").map((o) => (o as HTMLOptionElement).value);
    expect(opciones).toContain("palé");
    expect(opciones).not.toContain("caja");
    expect(opciones).not.toContain("saco");
    poner("Unidad 2", "palé");
    poner("Contenido de palé", "40");
    poner("Unidad de palé", "caja");
    expect(screen.getByText("480 ud")).toBeInTheDocument();
  });

  it("propone la equivalencia entre unidades que miden lo mismo", () => {
    montar({ ...formularioVacio(), unidad: "kg" });
    pulsar("+ Añadir unidad");
    poner("Unidad 1", "t");
    expect((screen.getByLabelText("Contenido de t") as HTMLInputElement).value).toBe("1000");
  });

  it("con «Otra unidad» se escribe una propia, y reconoce las del maestro escritas de otra forma", () => {
    montar({ ...formularioVacio(), unidad: "ud" });
    const escribir = (texto: string) => {
      const nueva = within(screen.getByLabelText("Unidad base")).getByRole("option", { name: "Otra unidad…" }) as HTMLOptionElement;
      poner("Unidad base", nueva.value);
      poner("Unidad base", texto);
      fireEvent.blur(screen.getByLabelText("Unidad base"));
    };
    escribir("big bag");
    expect(form.unidad).toBe("big bag");
    escribir("Pallet");
    expect(form.unidad).toBe("palé");
    escribir("");
    expect(form.unidad).toBe("palé");
  });

  it("avisa de que cambiar la unidad base no convierte lo que ya hay", () => {
    montar(formularioDe(ARTICULO), "ud");
    expect(screen.queryByRole("status")).toBeNull();
    poner("Unidad base", "kg");
    expect(screen.getByRole("status")).toHaveTextContent("no se convierten existencias, precios ni documentos anteriores");
  });
});

describe("Códigos de barras del artículo", () => {
  it("avisa del dígito de control mal copiado y lo corrige", () => {
    montar({ ...formularioDe(ARTICULO), codigosBarras: [] });
    pulsar("+ Añadir código");
    poner("Código de barras 1", "8412345678901");
    expect(screen.getByText(/Dígito de control incorrecto/)).toBeInTheDocument();
    // Un código propio de 13 cifras puede no llevarlo: se marca como interno.
    poner("Tipo del código 1", "Interno");
    expect(screen.queryByText(/sería/)).toBeNull();
    poner("Tipo del código 1", "Ean13");
    pulsar("Corregir");
    expect(form.codigosBarras).toMatchObject([{ codigo: "8412345678905", principal: true, interno: false }]);
  });

  it("el Intro del lector abre la fila siguiente", () => {
    montar({ ...formularioDe(ARTICULO), codigosBarras: [] });
    pulsar("+ Añadir código");
    poner("Código de barras 1", "8412345678905");
    fireEvent.keyDown(screen.getByLabelText("Código de barras 1"), { key: "Enter" });
    expect(screen.getByLabelText("Código de barras 2")).toHaveFocus();
    // Con la fila vacía, Intro no añade más.
    fireEvent.keyDown(screen.getByLabelText("Código de barras 2"), { key: "Enter" });
    expect(screen.queryByLabelText("Código de barras 3")).toBeNull();
  });

  it("propone el DUN-14 de los envases que no tienen código", () => {
    montar(formularioDe(ARTICULO));
    pulsar("Proponer DUN-14 de caja");
    expect(form.codigosBarras[1]).toMatchObject({ codigo: "19788412345671", unidad: "caja", principal: false });
    expect(screen.queryByRole("button", { name: /Proponer DUN-14/ })).toBeNull();
  });

  it("al quitar el principal, lo es el que queda", () => {
    montar({ ...formularioDe(ARTICULO), codigosBarras: [
      { clave: "a", codigo: "8412345678905", unidad: "", principal: true, interno: false }, { clave: "b", codigo: "ABC", unidad: "", principal: false, interno: true },
    ] });
    pulsar("Quitar el código 1");
    expect(form.codigosBarras).toMatchObject([{ codigo: "ABC", principal: true }]);
  });
});
