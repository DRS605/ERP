import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { porGrupo, type Alcance, type AlcancesArticulos, type CambioComun, type CampoFicha, type ResultadoFichas, alcancesDe } from "../lib/fichasArticulo";
import type { Familia } from "../lib/familias";
import { etiquetaImpuesto, useImpuestos } from "../lib/impuestos";
import { useFabricantes, useMarcas } from "../lib/marcas";
import { useUnidades } from "../lib/unidades";
import { SelectorUnidad } from "./SelectorUnidad";
import { SelectorVarios } from "./SelectorVarios";

const lista = <T,>(ruta: string) => api.get<T[]>(ruta).then((l) => (Array.isArray(l) ? l : [])).catch(() => [] as T[]);

/** Los datos que se pueden poner; null mientras se leen. */
export function useCamposFicha(): CampoFicha[] | null {
  const [campos, setCampos] = useState<CampoFicha[] | null>(null);
  useEffect(() => {
    let vivo = true;
    void lista<CampoFicha>("/productos/campos").then((l) => vivo && setCampos(l));
    return () => {
      vivo = false;
    };
  }, []);
  return campos;
}

/** Pregunta qué cambiaría un momento después del último cambio. `cuerpo` null = aún no se puede preguntar. */
export function usePrevioFichas(ruta: string, cuerpo: object | null) {
  const [previo, setPrevio] = useState<ResultadoFichas | null>(null);
  const [error, setError] = useState("");
  const pedido = cuerpo ? JSON.stringify(cuerpo) : null;
  useEffect(() => {
    setPrevio(null);
    setError("");
    if (!pedido) return;
    let vivo = true;
    const espera = setTimeout(() => {
      api.post<ResultadoFichas>(ruta, { ...JSON.parse(pedido), previsualizar: true })
        .then((r) => vivo && setPrevio(r))
        .catch((e: Error) => vivo && setError(e.message || "No se pudo calcular qué cambia."));
    }, 350);
    return () => {
      vivo = false;
      clearTimeout(espera);
    };
  }, [ruta, pedido]);
  return { previo, error };
}

/** Los que se eligen de una lista: la ayuda de cómo se escriben en un fichero no les hace falta. */
const SE_ELIGEN = new Set<CampoFicha["clase"]>(["SiNo", "Opcion", "Familia", "Proveedor", "Actividad", "Actividades", "Unidad", "Iva", "CentroCoste"]);

export function QueArticulos({ alcances, valor, onCambio }: { alcances: AlcancesArticulos; valor: Alcance; onCambio: (a: Alcance) => void }) {
  const opciones = alcancesDe(alcances);
  return (
    <div className="ancha">
      <label htmlFor="fa_alcance">Artículos</label>
      <select id="fa_alcance" value={valor} onChange={(e) => onCambio(e.target.value as Alcance)}>
        {opciones.map((o) => <option key={o.valor} value={o.valor}>{o.nombre}</option>)}
      </select>
    </div>
  );
}

/** Los datos que se ponen iguales en todos los artículos, uno por fila. */
export function CambiosComunes({ campos, cambios, onCambio }: { campos: CampoFicha[]; cambios: CambioComun[]; onCambio: (c: CambioComun[]) => void }) {
  const poner = (i: number, cambio: Partial<CambioComun>) => onCambio(cambios.map((c, n) => (n === i ? { ...c, ...cambio } : c)));
  const usados = new Set(cambios.map((c) => c.campo));
  const grupos = porGrupo(campos.filter((c) => c.enBloque));
  return (
    <div className="cambios-comunes">
      {cambios.map((c, i) => {
        const campo = campos.find((x) => x.clave === c.campo);
        return (
          <div className="cambio-comun" key={i}>
            <div>
              <label htmlFor={`cc_campo_${i}`}>Dato</label>
              <select id={`cc_campo_${i}`} value={c.campo} onChange={(e) => poner(i, { campo: e.target.value, valor: "", vacio: false })}>
                <option value="">Seleccionar</option>
                {grupos.map((g) => (
                  <optgroup key={g.grupo} label={g.grupo}>
                    {g.campos.filter((x) => x.clave === c.campo || !usados.has(x.clave)).map((x) => <option key={x.clave} value={x.clave}>{x.nombre}</option>)}
                  </optgroup>
                ))}
              </select>
            </div>
            <div className="cambio-valor">
              {campo && (
                <>
                  <label htmlFor={`cc_valor_${i}`}>{campo.nombre}</label>
                  <ValorDeCampo id={`cc_valor_${i}`} campo={campo} valor={c.valor} onCambio={(valor) => poner(i, { valor })} vacio={c.vacio} />
                  {campo.ayuda && !c.vacio && !SE_ELIGEN.has(campo.clase) && <p className="nota-campo" role="note">{campo.ayuda}</p>}
                </>
              )}
            </div>
            <div className="cambio-quitar">
              {campo && campo.clase !== "SiNo" && (
                <label className="casilla"><input type="checkbox" checked={c.vacio} onChange={(e) => poner(i, { vacio: e.target.checked, valor: "" })} /> Dejar vacío</label>
              )}
              {cambios.length > 1 && <button type="button" className="boton-icono" aria-label={`Quitar ${campo?.nombre ?? "el dato"}`} onClick={() => onCambio(cambios.filter((_, n) => n !== i))}>✕</button>}
            </div>
          </div>
        );
      })}
      <button type="button" className="btn small secondary" onClick={() => onCambio([...cambios, { campo: "", valor: "", vacio: false }])}>+ Otro dato</button>
    </div>
  );
}

interface Registro { id: string; codigo?: string | null; nombre: string; activo?: boolean; activa?: boolean }

function ValorDeCampo({ id, campo, valor, vacio, onCambio }: { id: string; campo: CampoFicha; valor: string; vacio: boolean; onCambio: (v: string) => void }) {
  if (vacio) return <input id={id} value="" disabled readOnly />;
  const elegir = (opciones: { valor: string; nombre: string }[]) => (
    <select id={id} value={valor} onChange={(e) => onCambio(e.target.value)}>
      <option value="">Seleccionar</option>
      {opciones.map((o) => <option key={o.valor} value={o.valor}>{o.nombre}</option>)}
    </select>
  );
  switch (campo.clase) {
    case "SiNo":
      return elegir([{ valor: "Sí", nombre: "Sí" }, { valor: "No", nombre: "No" }]);
    case "Opcion":
    case "CentroCoste":
      return elegir(campo.opciones.map((o) => ({ valor: o, nombre: o })));
    case "Iva":
      return <ElegirIva opciones={campo.opciones}>{elegir}</ElegirIva>;
    case "Familia":
      return <ElegirDe ruta="/familias" nombre={(f: Registro) => (f as unknown as Familia).rutaCompleta || f.nombre} clave={(f) => f.codigo || (f as unknown as Familia).rutaCompleta || f.nombre}>{elegir}</ElegirDe>;
    case "Proveedor":
      return <ElegirDe ruta="/proveedores">{elegir}</ElegirDe>;
    case "Actividad":
      return <ElegirDe ruta="/actividades" clave={(a) => a.nombre}>{elegir}</ElegirDe>;
    case "Actividades":
      return <Varias id={id} valor={valor} onCambio={onCambio} />;
    case "Marca":
    case "Fabricante":
      return <Escribir id={id} de={campo.clase} valor={valor} onCambio={onCambio} />;
    case "Unidad":
      return <Unidad id={id} valor={valor} onCambio={onCambio} />;
    case "Fecha":
      return <input id={id} type="date" value={valor} onChange={(e) => onCambio(e.target.value)} />;
    case "TextoLargo":
      return <textarea id={id} rows={3} value={valor} onChange={(e) => onCambio(e.target.value)} />;
    case "Numero":
      return <input id={id} inputMode="decimal" autoComplete="off" value={valor} onChange={(e) => onCambio(e.target.value)} />;
    default:
      return <input id={id} autoComplete="off" value={valor} onChange={(e) => onCambio(e.target.value)} />;
  }
}

type Pintar = (opciones: { valor: string; nombre: string }[]) => JSX.Element;

/** Uno de otro maestro, los que están de alta. Se manda como se escribiría en un fichero: por su código o, sin él, por su nombre. */
function ElegirDe({ ruta, children, nombre = (r) => (r.codigo ? `${r.codigo} · ${r.nombre}` : r.nombre), clave = (r) => r.codigo || r.nombre }: {
  ruta: string; children: Pintar; nombre?: (r: Registro) => string; clave?: (r: Registro) => string;
}) {
  const [registros, setRegistros] = useState<Registro[]>([]);
  useEffect(() => {
    let vivo = true;
    void lista<Registro>(ruta).then((l) => vivo && setRegistros(l));
    return () => {
      vivo = false;
    };
  }, [ruta]);
  return children(registros.filter((r) => r.activo !== false && r.activa !== false).map((r) => ({ valor: clave(r), nombre: nombre(r) })));
}

/** Varias actividades, por su nombre y separadas por punto y coma. */
function Varias({ id, valor, onCambio }: { id: string; valor: string; onCambio: (v: string) => void }) {
  const [actividades, setActividades] = useState<Registro[]>([]);
  useEffect(() => {
    let vivo = true;
    void lista<Registro>("/actividades").then((l) => vivo && setActividades(l));
    return () => {
      vivo = false;
    };
  }, []);
  return (
    <SelectorVarios id={id} anadir="Añadir actividad" valores={valor ? valor.split("; ") : []} opciones={actividades.map((a) => ({ id: a.nombre, nombre: a.nombre, activo: a.activa }))} onCambio={(v) => onCambio(v.join("; "))} />
  );
}

function ElegirIva({ opciones, children }: { opciones: string[]; children: Pintar }) {
  const { impuestos } = useImpuestos();
  return children(opciones.map((o) => {
    const suyo = impuestos.find((i) => i.codigo === o);
    return { valor: o, nombre: suyo ? etiquetaImpuesto(suyo) : o };
  }));
}

function Escribir({ id, de, valor, onCambio }: { id: string; de: "Marca" | "Fabricante"; valor: string; onCambio: (v: string) => void }) {
  const marcas = useMarcas();
  const fabricantes = useFabricantes();
  const nombres = de === "Marca" ? (marcas ?? []).filter((m) => m.activa).map((m) => m.nombre) : (fabricantes ?? []).filter((f) => f.activo).map((f) => f.nombre);
  return (
    <>
      <input id={id} list={`${id}_lista`} autoComplete="off" value={valor} onChange={(e) => onCambio(e.target.value)} />
      <datalist id={`${id}_lista`}>{nombres.map((n) => <option key={n} value={n} />)}</datalist>
    </>
  );
}

function Unidad({ id, valor, onCambio }: { id: string; valor: string; onCambio: (v: string) => void }) {
  return <SelectorUnidad id={id} valor={valor} unidades={useUnidades() ?? []} onCambio={onCambio} />;
}
