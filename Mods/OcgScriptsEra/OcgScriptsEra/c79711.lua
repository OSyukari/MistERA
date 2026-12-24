--淫画の盗作 / 淫画的剽窃 / Painting Plagiarism
local s,id=GetID()
function s.initial_effect(c)
	--① Target 1 face-up "Painting" monster you control that has copied a card's name; add 1 S/T sharing an archetype with the copied card from opp Deck/GY
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end
function s.collectSetcodes(ref)
	local sets={}
	if not ref then return sets end
	for base=1,0xfff do
		if ref:IsSetCard(base) then
			local matchedSub=false
			for hi=1,15 do
				local full=hi*0x1000+base
				if ref:IsSetCard(full) then
					sets[#sets+1]=full
					matchedSub=true
				end
			end
			if not matchedSub then
				sets[#sets+1]=base
			end
		end
	end
	return sets
end
local ALL_LOC=LOCATION_DECK+LOCATION_HAND+LOCATION_MZONE+LOCATION_SZONE+LOCATION_GRAVE+LOCATION_REMOVED+LOCATION_EXTRA
function s.findRefCard(code)
	if not code or code<=0 then return nil end
	local g=Duel.GetMatchingGroup(function(tc) return tc:GetOriginalCode()==code end,0,ALL_LOC,ALL_LOC,nil)
	return g:GetFirst()
end
function s.copiedCode(tc)
	local oc=Era.OriginCode(tc)
	if oc~=tc:GetOriginalCode() then return oc end
	return 0
end
function s.stmatch(st,sets)
	if not (st:IsType(TYPE_SPELL+TYPE_TRAP) and st:IsAbleToHand()) then return false end
	for _,sc in ipairs(sets) do
		if st:IsSetCard(sc) then return true end
	end
	return false
end
function s.tgfilter(tc,tp)
	if not (tc:IsFaceup() and tc:IsSetCard(SET_ERA_PAINTING)) then return false end
	local cc=s.copiedCode(tc)
	if cc<=0 then return false end
	local ref=s.findRefCard(cc)
	if not ref then return false end
	local sets=s.collectSetcodes(ref)
	if #sets==0 then return false end
	return Duel.IsExistingMatchingCard(s.stmatch,tp,0,LOCATION_DECK+LOCATION_GRAVE,1,nil,sets)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(tp) and s.tgfilter(chkc,tp) end
	if chk==0 then return Duel.IsExistingTarget(s.tgfilter,tp,LOCATION_MZONE,0,1,nil,tp) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TARGET)
	Duel.SelectTarget(tp,s.tgfilter,tp,LOCATION_MZONE,0,1,1,nil,tp)
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,1-tp,LOCATION_DECK+LOCATION_GRAVE)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetFirstTarget()
	if not tc or not tc:IsRelateToEffect(e) or tc:IsFacedown() then return end
	local cc=s.copiedCode(tc)
	local ref=s.findRefCard(cc)
	if not ref then return end
	local sets=s.collectSetcodes(ref)
	if #sets==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,aux.NecroValleyFilter(s.stmatch),tp,0,LOCATION_DECK+LOCATION_GRAVE,1,1,nil,sets)
	if #g>0 and Duel.SendtoHand(g,tp,REASON_EFFECT)>0 then
		Duel.ConfirmCards(1-tp,g)
	end
end
