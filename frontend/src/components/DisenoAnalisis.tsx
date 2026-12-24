import { useState } from "react";
import {
  coherente, condicionEscrita, CONDICIONES, MAXIMO_FILAS, MAXIMO_MEDIDAS, porGrupo,
  type Condicion, type Datos, type Diseno, type OperadorCondicion, type OrdenSobre,
} from "../lib/analisis";

interface Props {
  diseno: Diseno;
  catalogo: Datos[];
  datos: Datos;
  onCambio: (diseno: Diseno) => void;
  onDatos: (clave: string) => void;
  onCerrar: () => void;
}

interface Opcion { clave: string; nombre: string; grupo: string }

/** Varias dimensiones o medidas en su orden: se añaden, se quitan y se suben o bajan. */
function ListaOrdenada({ id, titulo, elegidas, opciones, maximo, onCambio }: { id: string; titulo: string; elegidas: string[]; opciones: Opcion[]; maximo: number; onCambio: (claves: string[]) => void }) {
  const mover = (i: number, a: number) => { const otra = [...elegidas]; [otra[i], otra[a]] = [otra[a], otra[i]]; onCambio(otra); };
  const quedan = opciones.filter((o) => !elegidas.includes(o.clave));
  return (
    <div className="seccion-diseno">
      <h3>{titulo}</h3>
      {elegidas.length > 0 && (
        <ol aria-label={titulo}>
          {elegidas.map((clave, i) => {
            const nombre = opciones.find((o) => o.clave === clave)?.nombre ?? clave;
            return (
              <li key={clave}>
                <span>{nombre}</span>
                <button type="button" aria-label={`Subir ${nombre}`} disabled={i === 0} onClick={() => mover(i, i - 1)}>↑</button>
                <button type="button" aria-label={`Bajar ${nombre}`} disabled={i === elegidas.length - 1} onClick={() => mover(i, i + 1)}>↓</button>
                <button type="button" aria-label={`Quitar ${nombre}`} onClick={() => onCambio(elegidas.filter((c) => c !== clave))}>✕</button>
              </li>
            );
          })}
        </ol>
      )}
      {elegidas.length < maximo && (
        <select id={id} aria-label={`Añadir a ${titulo.toLowerCase()}`} value="" onChange={(e) => e.target.value && onCambio([...elegidas, e.target.value])}>
          <option value="">Añadir</option>
          <Opciones lista={quedan} />
        </select>
      )}
    </div>
  );
}

const Opciones = ({ lista }: { lista: Opcion[] }) => <>{porGrupo(lista).map(([grupo, suyas]) => <optgroup key={grupo} label={grupo}>{suyas.map((o) => <option key={o.clave} value={o.clave}>{o.nombre}</option>)}</optgroup>)}</>;

const numero = (texto: string) => (texto.trim() === "" ? NaN : Number(texto.trim().replace(/\./g, "").replace(",", ".")));

function Condiciones({ diseno, datos, onCambio }: { diseno: Diseno; datos: Datos; onCambio: (condiciones: Condicion[]) => void }) {
  const [medida, setMedida] = useState(diseno.medidas[0]);
  const [operador, setOperador] = useState<OperadorCondicion>("MayorQue");
  const [valor, setValor] = useState("");
  const [hasta, setHasta] = useState("");
  const vale = !Number.isNaN(numero(valor)) && (operador !== "Entre" || !Number.isNaN(numero(hasta)));
  const anadir = () => { onCambio([...diseno.condiciones, { medida, operador, valor: numero(valor), hasta: operador === "Entre" ? numero(hasta) : null }]); setValor(""); setHasta(""); };
  return (
    <div className="seccion-diseno">
      <h3>Condiciones</h3>
      {diseno.condiciones.length > 0 && (
        <ul aria-label="Condiciones">
          {diseno.condiciones.map((c, i) => {
            const texto = condicionEscrita(c, datos.medidas.find((m) => m.clave === c.medida));
            return <li key={texto}><span>{texto}</span><button type="button" aria-label={`Quitar ${texto}`} onClick={() => onCambio(diseno.condiciones.filter((_, n) => n !== i))}>✕</button></li>;
          })}
        </ul>
      )}
      <form className="nueva-condicion" onSubmit={(e) => { e.preventDefault(); if (vale) anadir(); }}>
        <select aria-label="Medida de la condición" value={medida} onChange={(e) => setMedida(e.target.value)}><Opciones lista={datos.medidas} /></select>
        <select aria-label="Operador de la condición" value={operador} onChange={(e) => setOperador(e.target.value as OperadorCondicion)}>{Object.entries(CONDICIONES).map(([o, nombre]) => <option key={o} value={o}>{nombre}</option>)}</select>
        <input className="num" inputMode="decimal" aria-label={operador === "Entre" ? "Desde" : "Valor de la condición"} value={valor} onChange={(e) => setValor(e.target.value)} />
        {operador === "Entre" && <input className="num" inputMode="decimal" aria-label="Hasta" value={hasta} onChange={(e) => setHasta(e.target.value)} />}
        <button type="submit" className="btn small secondary" disabled={!vale}>Añadir</button>
      </form>
    </div>
  );
}

/** El diseño del informe: de dónde salen los datos, las filas, las columnas, las medidas, las condiciones y el orden. */
export function DisenoAnalisis({ diseno: d, catalogo, datos, onCambio, onDatos, onCerrar }: Props) {
  const poner = (cambio: Partial<Diseno>) => onCambio(coherente({ ...d, ...cambio }));
  const enFilas = datos.dimensiones.filter((x) => d.filas.includes(x.clave));
  const enMedidas = datos.medidas.filter((x) => d.medidas.includes(x.clave));
  const comparado = d.comparar !== "Ninguna";
  return (
    <aside className="tarjeta-lista panel-diseno" aria-label="Diseño del informe">
      <div className="cabecera-diseno"><h2>Diseño</h2><button type="button" className="btn small terciario" aria-label="Cerrar diseño" onClick={onCerrar}>✕</button></div>
      <div className="seccion-diseno">
        <label htmlFor="da_datos">Origen de datos</label>
        <select id="da_datos" value={d.datos} onChange={(e) => onDatos(e.target.value)}>{catalogo.map((x) => <option key={x.clave} value={x.clave}>{x.nombre}</option>)}</select>
      </div>
      <ListaOrdenada id="da_filas" titulo="Filas" elegidas={d.filas} opciones={datos.dimensiones.filter((x) => x.clave !== d.columna)} maximo={MAXIMO_FILAS} onCambio={(filas) => poner({ filas })} />
      <div className="seccion-diseno">
        <h3><label htmlFor="da_columna">Columnas</label></h3>
        <select id="da_columna" value={d.columna} onChange={(e) => poner({ columna: e.target.value })}><option value="">Ninguna</option><Opciones lista={datos.dimensiones.filter((x) => !d.filas.includes(x.clave))} /></select>
      </div>
      <ListaOrdenada id="da_medidas" titulo="Medidas" elegidas={d.medidas} opciones={datos.medidas} maximo={MAXIMO_MEDIDAS} onCambio={(medidas) => medidas.length > 0 && poner({ medidas })} />
      {d.filas.length > 0 && (
        <>
          <Condiciones key={d.datos} diseno={d} datos={datos} onCambio={(condiciones) => poner({ condiciones })} />
          <div className="seccion-diseno">
            <h3>Orden</h3>
            <select aria-label="Ordenar por" value={d.orden} onChange={(e) => poner({ orden: e.target.value, ascendente: d.filas.includes(e.target.value) })}>
              <option value="">Automático</option>
              <optgroup label="Medidas">{enMedidas.map((x) => <option key={x.clave} value={x.clave}>{x.nombre}</option>)}</optgroup>
              <optgroup label="Dimensiones">{enFilas.map((x) => <option key={x.clave} value={x.clave}>{x.nombre}</option>)}</optgroup>
            </select>
            {d.orden && <select aria-label="Sentido" value={d.ascendente ? "asc" : "desc"} onChange={(e) => poner({ ascendente: e.target.value === "asc" })}><option value="desc">Descendente</option><option value="asc">Ascendente</option></select>}
            {comparado && d.medidas.includes(d.orden) && (
              <select aria-label="Valor de la comparación" value={d.ordenSobre} onChange={(e) => poner({ ordenSobre: e.target.value as OrdenSobre })}><option value="Actual">Periodo actual</option><option value="Anterior">Periodo anterior</option><option value="Diferencia">Diferencia</option></select>
            )}
          </div>
          <div className="seccion-diseno">
            <h3><label htmlFor="da_limite">Número de grupos</label></h3>
            <input id="da_limite" className="num" type="number" min={1} max={1000} placeholder="Todos" value={d.limite ?? ""} onChange={(e) => poner({ limite: Number(e.target.value) >= 1 ? Math.min(1000, Math.floor(Number(e.target.value))) : null })} />
          </div>
        </>
      )}
      <div className="seccion-diseno">
        <h3>Presentación</h3>
        <label className="casilla"><input type="checkbox" checked={d.grafico} onChange={(e) => poner({ grafico: e.target.checked })} /> Gráfico</label>
        <label className="casilla"><input type="checkbox" checked={d.participacion} onChange={(e) => poner({ participacion: e.target.checked })} /> Participación en el total</label>
        <label className="casilla"><input type="checkbox" checked={d.abc} onChange={(e) => poner({ abc: e.target.checked })} /> Clasificación ABC</label>
      </div>
    </aside>
  );
}
