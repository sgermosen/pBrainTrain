// What the rivals say when they take a wagon and when they lose it.
import { pick } from '../core/random.js';

export const RIVALS = {
  laguna: {
    name: 'La Laguna', does: 'Se lleva lo que no sabías.',
    takes: ['¿Eso? Ni idea. Ven, métete al charco.', 'Lo que no se sabe cae aquí, en lo fresquito.', 'No pasa nada: yo tampoco lo sabía.'],
    gives: ['¡Croac! Me secaste el charco.', 'Bueno… el agua ya estaba fría.'],
  },
  prisa: {
    name: 'La Prisa', does: 'Se lleva lo que contestas sin leer.',
    takes: ['¡Zas! {s} segundos te tomó. Gracias por el vagón.', '¿Leíste la pregunta? Yo tampoco.', 'Quien corre no lee. ¡Adiós!'],
    gives: ['¡Ay, frené tarde!', '¿Quién puso esa curva ahí?'],
  },
  despiste: {
    name: 'El Despiste', does: 'Se lleva las que traían trampa.',
    takes: ['¿No viste la trampa? Yo tampoco veo mis lentes.', 'Estaba ahí mismo. Igual que mis lentes.', 'Casi, casi. ¿Has visto mis lentes?'],
    gives: ['¿Qué vagón? ¿Yo tenía un vagón?', 'Ah, ¿era tuyo? Juraría que era mío.'],
  },
  embuste: {
    name: 'Don Embuste', does: 'Se lleva lo que todos repiten y no es verdad.',
    takes: ['Eso me llegó en una cadena. ¡Y te lo creíste!', 'Lo repite todo el mundo… por eso te lo vendí.', 'Mi especialidad: mentiras que suenan a verdad.'],
    gives: ['Detalles, detalles…', 'Me descubriste. Pero qué bien sonaba, ¿no?'],
  },
  olvido: {
    name: 'El Olvido', does: 'Se lleva lo que ya sabías.',
    takes: ['Esto lo sabías… ¿verdad?', 'Yo te lo guardo. No te acuerdes de mí.', 'Lo tenías en la punta de la lengua. Mañana te lo traigo.'],
    gives: ['Ya no me acuerdo a qué vine.', 'Vaya, sí te acordabas.'],
  },
};

const seconds = new Intl.NumberFormat('es-DO', { minimumFractionDigits: 1, maximumFractionDigits: 1 });
export const takes = (key, elapsedMs) => pick(RIVALS[key].takes, Math.random).replace('{s}', seconds.format(elapsedMs / 1000));
export const gives = (key) => pick(RIVALS[key].gives, Math.random);
