/**
 * 面板结构注册表
 * 每个 JSON 结构注册一个 schema，导入时按 detect 自动识别
 * 新增 JSON 只需要加一个 core/schemas/xxx.js，不用改界面
 */
(function (root) {
  'use strict';

  var schemas = [];

  // 同一个 JSON 可能匹配多个 detect，先注册的优先
  function register(schema) {
    schemas.push(schema);
  }
  function detect(raw) {
    for (var i = 0; i < schemas.length; i++) {
      if (schemas[i].detect(raw)) return schemas[i];
    }
    return null;
  }
  function get(id) {
    for (var i = 0; i < schemas.length; i++) {
      if (schemas[i].id === id) return schemas[i];
    }
    return null;
  }

  root.PanelRegistry = {
    register: register,
    list: schemas,
    detect: detect,
    get: get
  };
})(typeof globalThis !== 'undefined' ? globalThis : this);
