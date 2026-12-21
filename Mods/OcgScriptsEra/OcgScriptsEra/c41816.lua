-- Gem-Knight Gusto Caam
local s,id=GetID()
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddXyzProcedure(c,nil,4,2)
	local draw=Effect.CreateEffect(c)
	draw:SetType(EFFECT_TYPE_IGNITION)
	draw:SetRange(LOCATION_MZONE)
	draw:SetCountLimit(1,id)
	draw:SetDescription(aux.Stringid(id,0))
	draw:SetCategory(CATEGORY_DRAW)
	draw:SetCost(s.drawcost)
	draw:SetTarget(s.drawtg)
	draw:SetOperation(s.draw)
	c:RegisterEffect(draw)
	local revive=draw:Clone()
	revive:SetProperty(EFFECT_FLAG_CARD_TARGET)
	revive:SetDescription(aux.Stringid(id,1))
	revive:SetCategory(CATEGORY_SPECIAL_SUMMON)
	revive:SetCost(s.cost)
	revive:SetTarget(s.revivetg)
	revive:SetOperation(s.revive)
	c:RegisterEffect(revive)
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return e:GetHandler():CheckRemoveOverlayCard(tp,1,REASON_COST) end
	e:GetHandler():RemoveOverlayCard(tp,1,1,REASON_COST)
end
function s.recycle(tc)
	return tc:IsType(TYPE_MONSTER) and tc:IsAbleToDeckAsCost()
end
function s.drawcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return s.cost(e,tp,eg,ep,ev,re,r,rp,0)
		and Duel.IsExistingMatchingCard(s.recycle,tp,LOCATION_GRAVE,0,2,nil) end
	s.cost(e,tp,eg,ep,ev,re,r,rp,1)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TODECK)
	local g=Duel.SelectMatchingCard(tp,s.recycle,tp,LOCATION_GRAVE,0,2,2,nil)
	Duel.SendtoDeck(g,nil,SEQ_DECKSHUFFLE,REASON_COST)
end
function s.drawtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsPlayerCanDraw(tp,1) end
	Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,tp,1)
end
function s.draw(e,tp)
	Duel.Draw(tp,1,REASON_EFFECT)
end
function s.filter(tc,e,tp)
	return tc:IsSetCard(SET_GUSTO) and tc:IsType(TYPE_MONSTER)
		and tc:IsCanBeSpecialSummoned(e,0,tp,false,false)
end
function s.revivetg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_GRAVE) and chkc:IsControler(tp) and s.filter(chkc,e,tp) end
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and Duel.IsExistingTarget(s.filter,tp,LOCATION_GRAVE,0,1,nil,e,tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SPSUMMON)
	local g=Duel.SelectTarget(tp,s.filter,tp,LOCATION_GRAVE,0,1,1,nil,e,tp)
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,g,1,tp,LOCATION_GRAVE)
end
function s.revive(e,tp)
	local tc=Duel.GetFirstTarget()
	if tc and tc:IsRelateToEffect(e) and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		Duel.SpecialSummon(tc,0,tp,tp,false,false,POS_FACEUP)
	end
end
