-- Royal Climax Magic Library (79811)
-- JP 79811_王立絶頂魔導図書館.ERB
local s,id=GetID()
local SET_CLIMAX_MAGIC=SET_CLIMAX_MAGIC or 0xe65

function s.initial_effect(c)
	-- ①: Add 1 E.R.A Spell/Trap from Deck; optionally remove 3 Spell Counters from field to create 1 random generic E.R.A Spell/Trap in hand; Spellcaster SS lock
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_TOHAND+CATEGORY_SEARCH)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetCountLimit(1,id)
	e1:SetTarget(s.target)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.thfilter(c)
	return (c:IsSetCard(SET_CLIMAX_MAGIC) or Era.IsEraCard(c)) and c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsAbleToHand()
end
function s.ctfilter(c,tp)
	return c:IsFaceup() and c:IsCanRemoveCounter(tp,0x1,3,REASON_EFFECT)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.thfilter,tp,LOCATION_DECK,0,1,nil) end
	Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
	local g=Duel.SelectMatchingCard(tp,s.thfilter,tp,LOCATION_DECK,0,1,1,nil)
	if #g>0 and Duel.SendtoHand(g,nil,REASON_EFFECT)>0 then
		Duel.ConfirmCards(1-tp,g)
		if Duel.IsExistingMatchingCard(s.ctfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,nil,tp)
			and Duel.SelectYesNo(tp,aux.Stringid(id,1)) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SELECT)
			local tc=Duel.SelectMatchingCard(tp,s.ctfilter,tp,LOCATION_ONFIELD,LOCATION_ONFIELD,1,1,nil,tp):GetFirst()
			if tc and tc:RemoveCounter(tp,0x1,3,REASON_EFFECT) then
				local pool=Era.ClimaxMagic.GENERIC_ERA_ST
				if pool and #pool>0 then
					local code=pool[math.random(1,#pool)]
					local tk=Duel.CreateToken(tp,code)
					Duel.SendtoHand(tk,nil,REASON_EFFECT)
					Duel.ConfirmCards(1-tp,tk)
				end
			end
		end
		local lock=Effect.CreateEffect(e:GetHandler())
		lock:SetType(EFFECT_TYPE_FIELD)
		lock:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
		lock:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
		lock:SetTargetRange(1,0)
		lock:SetTarget(function(_,sc) return not sc:IsRace(RACE_SPELLCASTER) end)
		lock:SetReset(RESET_PHASE+PHASE_END)
		Duel.RegisterEffect(lock,tp)
	end
end
