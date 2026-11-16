// 面板用的 CodeMirror 6 单文件打包入口。
// 只在这里 import，构建产物写到 ../vendor/codemirror.js（window.PanelCodeMirror）。
// 重新打包：node tools/story-editor/.build/build.mjs
import { EditorState, Compartment, EditorSelection } from '@codemirror/state';
import {
  EditorView,
  Decoration,
  ViewPlugin,
  keymap,
  placeholder as cmPlaceholder,
  drawSelection,
  highlightActiveLine,
  highlightSpecialChars,
  hoverTooltip,
  tooltips
} from '@codemirror/view';
import { defaultKeymap, history, historyKeymap, indentWithTab } from '@codemirror/commands';
import {
  autocompletion,
  startCompletion,
  closeCompletion,
  completionStatus
} from '@codemirror/autocomplete';
import { syntaxHighlighting, HighlightStyle, bracketMatching } from '@codemirror/language';
import { tags } from '@lezer/highlight';

export {
  EditorState,
  Compartment,
  EditorSelection,
  EditorView,
  Decoration,
  ViewPlugin,
  keymap,
  cmPlaceholder,
  drawSelection,
  highlightActiveLine,
  highlightSpecialChars,
  hoverTooltip,
  tooltips,
  defaultKeymap,
  history,
  historyKeymap,
  indentWithTab,
  autocompletion,
  startCompletion,
  closeCompletion,
  completionStatus,
  bracketMatching,
  syntaxHighlighting,
  HighlightStyle,
  tags
};
