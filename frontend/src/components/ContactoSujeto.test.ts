import { describe, it, expect } from "vitest";
import { bloqueDesde, bloqueVacio, cuerpoContacto, elementoDelError, fusionar, revisarContacto, type Contactabilidad } from "./ContactoSujeto";
import { provinciaAlCambiarCp, provinciaDeCp } from "../lib/provincias";

const EXISTENTE: Contactabilidad = {
  sujetoId: "s1", telefono: "963 00 00 00", movil: null, fax: null, web: null,
  emails: [{ id: "e1", email: "facturas@levante.es", uso: "Facturas", descripcion: null }],
  contactos: [{ id: "k1", nombre: "Ana", cargo: null, departamento: null, telefono: null, movil: null, email: null, principal: true, notas: null }],
  direcciones: [{
    id: "d1", uso: "Envio", nombre: "Almacén", calle: "C/ Mar 1", codigoPostal: "46001", poblacion: "Valencia", provincia: "Valencia/València", pais: "ES",
    predeterminada: true, contacto: null, telefono: null, observaciones: null,
  }],
  fichas: [],
};

describe("Bloque de contacto del sujeto", () => {
  it("el cuerpo conserva los ids, quita emails en blanco y manda null en lo vacío", () => {
    const b = bloqueDesde(EXISTENTE);
    b.emails.push({ clave: "n1", email: "  ", uso: "General", descripcion: "" });
    const c = cuerpoContacto(b);
    expect(c.emails).toEqual([{ id: "e1", email: "facturas@levante.es", uso: "Facturas", descripcion: null }]);
    expect(c.movil).toBeNull();
    expect(c.contactos[0]).toMatchObject({ id: "k1", nombre: "Ana", principal: true, cargo: null });
    expect(c.direcciones[0]).toMatchObject({ id: "d1", pais: "ES", predeterminada: true });
  });

  it("la zona de reparto viaja solo en las direcciones de envío", () => {
    const b = bloqueDesde({ ...EXISTENTE, direcciones: [{ ...EXISTENTE.direcciones[0], zonaRepartoId: "z1" }] });
    expect(b.direcciones[0].zonaRepartoId).toBe("z1");
    expect(cuerpoContacto(b).direcciones[0].zonaRepartoId).toBe("z1");
    b.direcciones[0].uso = "Facturacion";
    expect(cuerpoContacto(b).direcciones[0].zonaRepartoId).toBeNull();
    b.direcciones[0] = { ...b.direcciones[0], uso: "Envio", zonaRepartoId: "" };
    expect(cuerpoContacto(b).direcciones[0].zonaRepartoId).toBeNull();
  });

  it("al fusionar con lo que ya tenía el sujeto suma lo nuevo y no quita su principal ni su predeterminada", () => {
    const local = bloqueVacio();
    local.movil = "600 00 00 00";
    local.emails.push({ clave: "n1", email: "pedidos@x.es", uso: "Pedidos", descripcion: "" });
    local.personas.push({ clave: "n2", nombre: "Pedro", cargo: "", departamento: "", telefono: "", movil: "", email: "", notas: "", principal: true });
    local.direcciones.push({
      clave: "n3", uso: "Envio", nombre: "", calle: "C/ Sol 2", codigoPostal: "", poblacion: "Xàtiva", provincia: "", pais: "ES",
      contacto: "", telefono: "", observaciones: "", predeterminada: true, zonaRepartoId: "",
    });
    const f = fusionar(bloqueDesde(EXISTENTE), local);
    expect(f.telefono).toBe("963 00 00 00");
    expect(f.movil).toBe("600 00 00 00");
    expect(f.emails.map((e) => e.email)).toEqual(["facturas@levante.es", "pedidos@x.es"]);
    expect(f.personas.map((p) => [p.nombre, p.principal])).toEqual([["Ana", true], ["Pedro", false]]);
    expect(f.direcciones.map((d) => d.predeterminada)).toEqual([true, false]);
  });

  it("lee y manda el consentimiento de comunicaciones comerciales; sin indicar va sin fecha ni origen", () => {
    const b = bloqueDesde({ ...EXISTENTE, comunicaciones: { estado: "Acepta", fecha: "2025-03-12", origen: "Formulario web" } });
    expect([b.comunicaciones, b.fechaComunicaciones, b.origenComunicaciones]).toEqual(["Acepta", "2025-03-12", "Formulario web"]);
    expect(cuerpoContacto(b).comunicaciones).toEqual({ estado: "Acepta", fecha: "2025-03-12", origen: "Formulario web" });

    b.origenComunicaciones = " ";
    b.fechaComunicaciones = "";
    expect(cuerpoContacto(b).comunicaciones).toEqual({ estado: "Acepta", fecha: null, origen: null });

    b.comunicaciones = "SinIndicar";
    b.origenComunicaciones = "quedó escrito";
    expect(cuerpoContacto(b).comunicaciones).toEqual({ estado: "SinIndicar", fecha: null, origen: null });
    expect(bloqueDesde(EXISTENTE).comunicaciones).toBe("SinIndicar");
  });

  it("al fusionar, el consentimiento indicado en la ficha manda y sin indicar se queda el que tenía", () => {
    const existente = bloqueDesde({ ...EXISTENTE, comunicaciones: { estado: "Rechaza", fecha: "2025-01-10", origen: "Llamada" } });
    const sinTocar = fusionar(existente, bloqueVacio());
    expect([sinTocar.comunicaciones, sinTocar.fechaComunicaciones, sinTocar.origenComunicaciones]).toEqual(["Rechaza", "2025-01-10", "Llamada"]);

    const local = { ...bloqueVacio(), comunicaciones: "Acepta" as const, fechaComunicaciones: "2026-12-01", origenComunicaciones: "Contrato" };
    const indicado = fusionar(existente, local);
    expect([indicado.comunicaciones, indicado.fechaComunicaciones, indicado.origenComunicaciones]).toEqual(["Acepta", "2026-12-01", "Contrato"]);
  });

  it("revisa nombre de persona y dirección vacía antes de ir al servidor", () => {
    const b = bloqueVacio();
    expect(revisarContacto(b)).toBeNull();
    b.direcciones.push({
      clave: "n1", uso: "Envio", nombre: "Tienda", calle: " ", codigoPostal: "", poblacion: "", provincia: "", pais: "ES",
      contacto: "", telefono: "", observaciones: "", predeterminada: false, zonaRepartoId: "",
    });
    expect(revisarContacto(b)).toEqual({ mensaje: "Dirección «Tienda»: falta la calle o la población.", pestana: "direcciones" });
    b.personas.push({ clave: "n2", nombre: "", cargo: "", departamento: "", telefono: "", movil: "", email: "", notas: "", principal: false });
    expect(revisarContacto(b)?.pestana).toBe("personas");
  });
});

describe("Elemento al que se refiere un error", () => {
  const bloque = () => {
    const b = bloqueDesde(EXISTENTE);
    b.personas.push({ clave: "n1", nombre: "", cargo: "", departamento: "", telefono: "", movil: "", email: "", notas: "", principal: false });
    b.direcciones.push(
      { clave: "n2", uso: "Envio", nombre: "", calle: "C/ Sol 2", codigoPostal: "99 999", poblacion: "X", provincia: "", pais: "ES", contacto: "", telefono: "", observaciones: "", predeterminada: false, zonaRepartoId: "" },
      { clave: "n3", uso: "Otra", nombre: "", calle: "", codigoPostal: "", poblacion: "", provincia: "", pais: "ES", contacto: "", telefono: "", observaciones: "", predeterminada: false, zonaRepartoId: "" },
    );
    return b;
  };

  it("persona por su nombre, o la que no lo tiene", () => {
    expect(elementoDelError(bloque(), "Persona de contacto «Ana»: el email «a@» no es válido.")).toEqual({ tipo: "persona", clave: "k1" });
    expect(elementoDelError(bloque(), "Persona de contacto: el nombre es obligatorio.")).toEqual({ tipo: "persona", clave: "n1" });
  });

  it("dirección por su nombre, por el dato citado o la vacía", () => {
    expect(elementoDelError(bloque(), "Dirección «Almacén»: el teléfono «1» no es válido.")).toEqual({ tipo: "direccion", clave: "d1" });
    expect(elementoDelError(bloque(), "Dirección: El código postal «99999» no es válido en España.")).toEqual({ tipo: "direccion", clave: "n2" });
    expect(elementoDelError(bloque(), "Dirección: falta la calle o la población.")).toEqual({ tipo: "direccion", clave: "n3" });
  });

  it("otros errores no abren nada", () => {
    expect(elementoDelError(bloque(), "El email «x» no es válido.")).toBeNull();
  });
});

describe("Provincia por código postal", () => {
  it("las dos primeras cifras son la provincia del INE", () => {
    expect(provinciaDeCp("01001")).toBe("Araba/Álava");
    expect(provinciaDeCp("04 001")).toBe("Almería");
    expect(provinciaDeCp("52001")).toBe("Melilla");
    expect(provinciaDeCp("53001")).toBeNull();
    expect(provinciaDeCp("4600")).toBeNull();
  });

  it("solo rellena si está vacía o era la del código anterior, y solo en España", () => {
    expect(provinciaAlCambiarCp("28001", "", "", "ES")).toBe("Madrid");
    expect(provinciaAlCambiarCp("28001", "46001", "Valencia/València", "ES")).toBe("Madrid");
    expect(provinciaAlCambiarCp("28001", "46001", "Comunidad de Madrid", "ES")).toBe("Comunidad de Madrid");
    expect(provinciaAlCambiarCp("28001", "", "", "PT")).toBe("");
  });
});
