import { useEffect, useRef, useState } from "react";
import { escribir, fechasDe, OPERADORES, porGrupo, type Datos, type Diseno, type Filtro, type Operador, type Valor } from "../lib/analisis";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { Modal } from "./Modal";

interface ValorDeFiltro { valor: Valor; registros: number }
interface Props {
  datos: Datos;
  diseno: Diseno;
  /** El que se modifica, con los nombres de sus valores. Null = uno nuevo. */
  filtro: { filtro: Filtro; valores: Valor[] } | null;
  /** El filtro y cómo se llaman sus valores. */
  onAceptar: (filtro: Filtro, valores: Valor[]) => void;
  onCerrar: () => void;
}

const SIN_VALORES: Operador[] = ["ConValor", "SinValor"];

/** Un filtro del informe: la dimensión, cómo se compara y sus valores, que se eligen entre los que hay en el periodo. */
export function FiltroAnalisis({ datos, diseno, filtro, onAceptar, onCerrar }: Props) {
  const [dimension, setDimension] = useState(filtro?.filtro.dimension ?? "");
  const [operador, setOperador] = useState<Operador>(filtro?.filtro.operador ?? "Igual");
  const [texto, setTexto] = useState(filtro?.filtro.operador === "Contiene" ? filtro.filtro.valores.join(", ") : "");
  const [busca, setBusca] = useState("");
  const [elegidos, setElegidos] = useState<Valor[]>(filtro && filtro.filtro.operador !== "Contiene" ? filtro.valores : []);
  const [opciones, setOpciones] = useState<ValorDeFiltro[] | null>(null);
  const [error, setError] = useState("");
  const pedido = useRef(0);
  const elegida = datos.dimensiones.find((d) => d.clave === dimension);
  const operadores = (["Igual", "Distinto", "Contiene", "ConValor", "SinValor"] as Operador[]).filter((o) => (o !== "Contiene" || elegida?.conTexto) && (!elegida?.esFecha || !SIN_VALORES.includes(o)));
  const conLista = operador === "Igual" || operador === "Distinto";
  const fecha = datos.fechas.find((f) => f.clave === diseno.fecha) ?? datos.fechas[0];

  useEffect(() => {
    if (!dimension || !conLista) return;
    const numero = ++pedido.current;
    const espera = setTimeout(() => {
      const { desde, hasta } = fechasDe(diseno, fecha.prevista);
      api.get<ValorDeFiltro[]>(`/informes/analisis/${datos.clave}/valores${consultaDe({ dimension, texto: busca, fecha: fecha.clave, desde, hasta })}`)
        .then((v) => { if (numero === pedido.current) { setOpciones(v ?? []); setError(""); } })
        .catch((e: Error) => { if (numero === pedido.current) setError(e.message); });
    }, busca ? 250 : 0);
    return () => clearTimeout(espera);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [dimension, conLista, busca]);

  const clave = (v: Valor) => v.clave ?? "";
  const puesto = (v: Valor) => elegidos.some((e) => clave(e) === clave(v));
  // Los puestos que la búsqueda no trae siguen a la vista.
  const lista = [...elegidos.filter((e) => !opciones?.some((o) => clave(o.valor) === clave(e))).map((valor) => ({ valor, registros: null as number | null })), ...(opciones ?? [])];

  const aceptar = () => {
    if (!dimension) throw new Error("Selecciona una dimensión.");
    const valores = SIN_VALORES.includes(operador) ? [] : operador === "Contiene" ? texto.split(",").map((t) => t.trim()).filter(Boolean) : elegidos.map(clave);
    if (!valores.length && !SIN_VALORES.includes(operador)) throw new Error(operador === "Contiene" ? "Indica el texto." : "Selecciona algún valor.");
    onAceptar({ dimension, operador, valores }, conLista ? elegidos : []);
  };

  return (
    <Modal titulo={filtro ? "Modificar filtro" : "Añadir filtro"} textoGuardar="Aplicar" onCerrar={onCerrar} onGuardar={aceptar} conEscape>
      <div className="filtro-analisis">
        <div className="campo">
          <label htmlFor="fa_dimension">Dimensión</label>
          <select id="fa_dimension" value={dimension} onChange={(e) => { setDimension(e.target.value); setOperador("Igual"); setElegidos([]); setOpciones(null); setBusca(""); setTexto(""); }}>
            <option value="" />
            {porGrupo(datos.dimensiones).map(([grupo, suyas]) => <optgroup key={grupo} label={grupo}>{suyas.map((d) => <option key={d.clave} value={d.clave}>{d.nombre}</option>)}</optgroup>)}
          </select>
        </div>
        <div className="campo">
          <label htmlFor="fa_operador">Condición</label>
          <select id="fa_operador" value={operador} onChange={(e) => setOperador(e.target.value as Operador)}>{operadores.map((o) => <option key={o} value={o}>{OPERADORES[o]}</option>)}</select>
        </div>
        {operador === "Contiene" && <div className="campo entera"><label htmlFor="fa_texto">Texto</label><input id="fa_texto" value={texto} onChange={(e) => setTexto(e.target.value)} /></div>}
        {dimension && conLista && (
          <div className="entera">
            <input type="search" className="buscador" aria-label="Buscar valores" placeholder="Buscar" value={busca} onChange={(e) => setBusca(e.target.value)} />
            {error && <p className="aviso error" role="alert">{error}</p>}
            <div className="valores-filtro" role="group" aria-label="Valores">
              {!opciones && !error && <p className="muted" role="status">Cargando…</p>}
              {opciones && lista.length === 0 && <p className="vacio-ficha">Sin resultados.</p>}
              {lista.map(({ valor: v, registros }) => (
                <label key={clave(v)} className="casilla">
                  <input type="checkbox" checked={puesto(v)} onChange={() => setElegidos((antes) => (puesto(v) ? antes.filter((e) => clave(e) !== clave(v)) : [...antes, v]))} />
                  <span>{v.codigo && <span className="mono">{v.codigo} </span>}{v.nombre}</span>
                  {registros !== null && <small>{escribir(registros, "Entero")}</small>}
                </label>
              ))}
            </div>
          </div>
        )}
      </div>
    </Modal>
  );
}
