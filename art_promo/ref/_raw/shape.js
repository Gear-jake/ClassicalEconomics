const fs = require('fs');
const j = JSON.parse(fs.readFileSync('art_promo/ref/_raw/details.json', 'utf8'));
const rows = (j.response.publishedfiledetails || []).map(d => ({
  id: d.publishedfileid,
  sub: +d.subscriptions, life: +d.lifetime_subscriptions, views: +d.views, fav: +d.favorited,
  title: (d.title || '').replace(/\s+/g, ' ').slice(0, 90),
  tags: (d.tags || []).map(t => t.tag).join(','),
  prev: d.preview_url || '',
  desc: (d.description || '').replace(/\s+/g, ' ').slice(0, 150),
}));
rows.sort((a, b) => b.life - a.life);
console.log('TOTAL ' + rows.length);
for (const r of rows.slice(0, 50)) {
  console.log([r.id, r.life, r.sub, r.views, r.fav, r.title, r.tags, r.desc].join(' | '));
}
