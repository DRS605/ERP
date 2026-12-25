import { describe, expect, it } from "vitest";
import {
  anadirColumna, cambiarElemento, desplazarElemento, duplicarElemento, elementoNuevo, elementosDe, insertarElemento, moverElemento, nombreDeElemento, quitarColumna, quitarElemento, textosPropios, traducir,
  type DefinicionImpreso, type Diseno, type Elemento,
} from "./disenosImpresos";
import { historialDe, pasoDeHistorial } from "./historialDiseno";
import { insertar } from "./insertarFormula";
import { detrasDe, dondeCae } from "./soltarEnPagina";
import { prepararPagina } from "./svgPagina";

const texto = (id: string, resto: Partial<Elemento> = {}): Elemento => ({ id, tipo: "Texto", texto: id, ...resto });
const banda = (...columnas: Elemento[][]) => ({ columnas: columnas.map((elementos) => ({ elementos })) });
const DISENO: Diseno = { hoja: {}, cabecera: [banda([texto("logo")], [texto("titulo")])], cuerpo: [banda([texto("cliente")]), banda([texto("a"), texto("b")])], pie: [banda([texto("pagina")])], traducciones: {} };
/** El diseño en una línea: bandas separadas por «/», columnas por «|» y elementos por espacios. */
const dibujo = (d: Diseno, parte: "cabecera" | "cuerpo" | "pie" = "cuerpo") => d[parte].map((b) => b.columnas.map((c) => c.elementos.map((e) => e.id).join(" ")).join("|")).join(" / ");
const campo = (clave: string, nombre: string, fila: string | null = null) => ({ campo: { clave, nombre, formato: "Texto" as const, fila }, grupo: "Documento" });
const DEFINICION = { campos: [campo("Numero", "Número"), campo("Documento", "Clase de documento"), campo("Referencia", "Referencia del cliente"), campo("Linea.Descripcion", "Descripción", "Linea"), campo("Linea.Cantidad", "Cantidad", "Linea")] } as unknown as DefinicionImpreso;

describe("cambios en un diseño", () => {
  it("pone un elemento encima, debajo, a un lado y en una banda propia", () => {
    const n = texto("n");
    expect(dibujo(insertarElemento(DISENO, n, { junto: "b", lado: "encima" }))).toBe("cliente / a n b");
    expect(dibujo(insertarElemento(DISENO, n, { junto: "b", lado: "debajo" }))).toBe("cliente / a b n");
    expect(dibujo(insertarElemento(DISENO, n, { junto: "a", lado: "izquierda" }))).toBe("cliente / n|a b");
    expect(dibujo(insertarElemento(DISENO, n, { junto: "a", lado: "derecha" }))).toBe("cliente / a b|n");
    expect(dibujo(insertarElemento(DISENO, n, { parte: "cuerpo", banda: 1 }))).toBe("cliente / n / a b");
    expect(DISENO.cuerpo).toHaveLength(2);
  });

  it("mueve un elemento a otra parte y la banda que se queda vacía desaparece", () => {
    const d = moverElemento(DISENO, "cliente", { junto: "titulo", lado: "debajo" });
    expect(dibujo(d)).toBe("a b");
    expect(dibujo(d, "cabecera")).toBe("logo|titulo cliente");
    expect(dibujo(moverElemento(DISENO, "a", { junto: "a", lado: "debajo" }))).toBe("cliente / a b");
    expect(dibujo(moverElemento(DISENO, "logo", { junto: "titulo", lado: "derecha" }), "cabecera")).toBe("titulo|logo");
  });

  it("sube y baja dentro de su columna y sale a una banda propia al llegar al borde", () => {
    const una = desplazarElemento(DISENO, "b", -1);
    expect(dibujo(una)).toBe("cliente / b a");
    const dos = desplazarElemento(una, "b", -1);
    expect(dibujo(dos)).toBe("cliente / b / a");
    expect(dibujo(desplazarElemento(dos, "b", -1))).toBe("b / cliente / a");
    expect(dibujo(desplazarElemento(DISENO, "cliente", -1))).toBe("cliente / a b");
  });

  it("duplica, quita y cambia sin tocar los demás", () => {
    const { diseno, id } = duplicarElemento(DISENO, "a");
    expect(dibujo(diseno)).toBe(`cliente / a ${id} b`);
    expect(dibujo(quitarElemento(diseno, id))).toBe("cliente / a b");
    const cambiado = cambiarElemento(DISENO, "a", { texto: "otro", id: "x" });
    expect(elementosDe(cambiado).map((e) => [e.id, e.texto])).toContainEqual(["a", "otro"]);
  });

  it("añade columnas hasta seis y quitar la última quita la banda", () => {
    let d = DISENO;
    for (let i = 0; i < 9; i++) d = anadirColumna(d, "cuerpo", 0);
    expect(d.cuerpo[0].columnas).toHaveLength(6);
    expect(dibujo(quitarColumna(DISENO, "cuerpo", 0, 0))).toBe("a b");
  });

  it("un elemento nuevo solo lleva los campos que tiene el documento", () => {
    expect(elementoNuevo("Tabla", DEFINICION).columnas?.map((c) => c.titulo)).toEqual(["Descripción", "Cantidad"]);
    expect(elementoNuevo("Datos", DEFINICION).datos?.map((x) => x.valor)).toEqual(["{Referencia}"]);
    expect(elementoNuevo("Texto", DEFINICION).id).not.toBe(elementoNuevo("Texto", DEFINICION).id);
  });

  it("nombra los elementos por su contenido, con los nombres de los campos", () => {
    expect(nombreDeElemento(texto("Gracias por su confianza"), DEFINICION)).toBe("Texto: Gracias por su confianza");
    expect(nombreDeElemento(texto("x", { texto: "N.º {Numero}" }), DEFINICION)).toBe("Texto: N.º Número");
    expect(nombreDeElemento(texto("x", { texto: '{UNIR(" · "; Documento & " " & Numero)}' }), DEFINICION)).toBe("Texto: Clase de documento, Número");
    expect(nombreDeElemento({ id: "t", tipo: "Tabla", origen: "Linea" }, DEFINICION)).toBe("Tabla: Líneas");
    expect(nombreDeElemento({ id: "t", tipo: "Totales" }, DEFINICION)).toBe("Totales");
  });
});

describe("textos que se traducen", () => {
  it("van renglón a renglón, sin los que solo son campos", () => {
    const d: Diseno = { ...DISENO, cabecera: [], pie: [], cuerpo: [banda([texto("1", { texto: "Forma de pago: {FormaPago}\n{Numero}\nGracias" }), texto("2", { texto: '{UNIR(" · "; Documento & " " & Numero)}', rotulo: "Gracias" }), texto("3", { texto: '{SI(Total > 0; "A cobrar"; "")}' })])] };
    expect(textosPropios(d)).toEqual(["Forma de pago: {FormaPago}", "Gracias", '{SI(Total > 0; "A cobrar"; "")}']);
  });

  it("una traducción vacía se quita", () => {
    const d = traducir(DISENO, "Gracias", "en", "Thank you");
    expect(d.traducciones).toEqual({ Gracias: { en: "Thank you" } });
    expect(traducir(traducir(d, "Gracias", "fr", "Merci"), "Gracias", "en", " ").traducciones).toEqual({ Gracias: { fr: "Merci" } });
    expect(traducir(d, "Gracias", "en", "").traducciones).toEqual({});
  });
});

describe("deshacer y rehacer", () => {
  const poner = (t: string) => (d: Diseno) => cambiarElemento(d, "a", { texto: t });
  const leer = (d: Diseno) => elementosDe(d).find((e) => e.id === "a")!.texto;

  it("escribir seguido en un campo es un solo paso", () => {
    let h = historialDe(DISENO);
    for (const [t, ahora] of [["h", 1000], ["ho", 1200], ["hola", 1500]] as const) h = pasoDeHistorial(h, { que: "cambiar", cambio: poner(t), campo: "a.texto", ahora });
    expect(h.pasado).toHaveLength(1);
    h = pasoDeHistorial(h, { que: "cambiar", cambio: poner("hola, mundo"), campo: "a.texto", ahora: 9000 });
    expect(h.pasado).toHaveLength(2);
    h = pasoDeHistorial(h, { que: "deshacer" });
    expect(leer(h.presente)).toBe("hola");
    h = pasoDeHistorial(pasoDeHistorial(h, { que: "deshacer" }), { que: "deshacer" });
    expect(h.presente).toBe(DISENO);
    expect(leer(pasoDeHistorial(h, { que: "rehacer" }).presente)).toBe("hola");
  });

  it("un cambio nuevo quita lo que se podía rehacer, y uno que no cambia nada no cuenta", () => {
    let h = pasoDeHistorial(historialDe(DISENO), { que: "cambiar", cambio: poner("x"), ahora: 0 });
    h = pasoDeHistorial(h, { que: "deshacer" });
    expect(pasoDeHistorial(h, { que: "cambiar", cambio: (d) => d, ahora: 1 })).toBe(h);
    expect(pasoDeHistorial(h, { que: "cambiar", cambio: poner("y"), ahora: 1 }).futuro).toEqual([]);
  });
});

describe("insertar en una fórmula", () => {
  it("pone las llaves solo donde hacen falta", () => {
    expect(insertar("Son ", 4, 4, "Total", false)).toEqual({ texto: "Son {Total}", cursor: 11 });
    expect(insertar("Son {LETRAS()}", 12, 12, "Total", false)).toEqual({ texto: "Son {LETRAS(Total)}", cursor: 17 });
    expect(insertar("", 0, 0, "Total", true)).toEqual({ texto: "Total", cursor: 5 });
  });
  it("sustituye lo seleccionado y deja el cursor entre los paréntesis", () => {
    expect(insertar("a XX b", 2, 4, "LETRAS()", false, 1)).toEqual({ texto: "a {LETRAS()} b", cursor: 10 });
    expect(insertar("", 0, 0, "SI()", true, 1)).toEqual({ texto: "SI()", cursor: 3 });
  });
});

describe("soltar en la página", () => {
  const zona = (elementoId: string, x: number, y: number, ancho: number, alto: number) => ({ elementoId, x, y, ancho, alto });
  const PAGINA = { svg: "", ancho: 595, alto: 842, zonas: [zona("logo", 40, 40, 200, 60), zona("titulo", 300, 40, 250, 60), zona("cliente", 40, 120, 510, 60), zona("a", 40, 200, 510, 30), zona("b", 40, 230, 510, 30), zona("pagina", 40, 800, 510, 12)] };
  const NUEVO = { que: "nuevo", tipo: "Texto" } as const;

  it("en el centro va encima o debajo y en los bordes, al lado", () => {
    expect(dondeCae(PAGINA, DISENO, 300, 125, NUEVO)?.destino).toEqual({ junto: "cliente", lado: "encima" });
    expect(dondeCae(PAGINA, DISENO, 300, 175, NUEVO)?.destino).toEqual({ junto: "cliente", lado: "debajo" });
    expect(dondeCae(PAGINA, DISENO, 50, 150, NUEVO)?.destino).toEqual({ junto: "cliente", lado: "izquierda" });
    expect(dondeCae(PAGINA, DISENO, 545, 150, NUEVO)?.destino).toEqual({ junto: "cliente", lado: "derecha" });
  });
  it("entre dos bandas, en una nueva", () => {
    expect(dondeCae(PAGINA, DISENO, 300, 188, NUEVO)?.destino).toEqual({ parte: "cuerpo", banda: 1 });
    expect(dondeCae(PAGINA, DISENO, 300, 400, NUEVO)?.destino).toEqual({ parte: "cuerpo", banda: 2 });
  });
  it("una tabla no va en la cabecera y el propio elemento no cuenta", () => {
    expect(dondeCae(PAGINA, DISENO, 100, 60, { que: "nuevo", tipo: "Tabla" })).toBeNull();
    expect(dondeCae(PAGINA, DISENO, 300, 215, { que: "mover", id: "a", tipo: "Texto" })?.destino).toEqual({ parte: "cuerpo", banda: 1 });
    expect(dondeCae({ ...PAGINA, zonas: [] }, DISENO, 300, 300, NUEVO)?.destino).toEqual({ parte: "cuerpo", banda: 2 });
  });
  it("sin arrastrar, detrás del seleccionado", () => {
    expect(detrasDe(DISENO, "cliente", "Texto")).toEqual({ parte: "cuerpo", banda: 1 });
    expect(detrasDe(DISENO, "logo", "Tabla")).toEqual({ parte: "cuerpo", banda: 2 });
    expect(detrasDe(DISENO, null, "Texto")).toEqual({ parte: "cuerpo", banda: 2 });
  });
});

describe("el dibujo de una página", () => {
  it("cada página usa sus propios identificadores", () => {
    const svg = prepararPagina('<svg xmlns="http://www.w3.org/2000/svg" width="595" height="842"><defs><clipPath id="c1"/></defs><g clip-path="url(#c1)"><use href="#c1"/></g></svg>', "p2-")!;
    expect(svg).toContain('id="p2-c1"');
    expect(svg).toContain('clip-path="url(#p2-c1)"');
    expect(svg).toContain('href="#p2-c1"');
    expect(svg).toContain('viewBox="0 0 595 842"');
  });
  it("sin código ni ficheros de fuera", () => {
    const svg = prepararPagina('<svg xmlns="http://www.w3.org/2000/svg"><script>alert(1)</script><rect onclick="x()" fill="url(https://fuera/x)"/><image href="https://fuera/i.png"/><image href="data:image/png;base64,AA"/><a href="javascript:x"><text>Hola</text></a></svg>', "p1-")!;
    expect(svg).not.toMatch(/script|onclick|fuera/);
    expect(svg).toContain("data:image/png;base64,AA");
    expect(prepararPagina("no es un dibujo", "p1-")).toBeNull();
  });
});
