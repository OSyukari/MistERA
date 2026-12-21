local s,id=GetID()
local M=Era.MC

function s.initial_effect(c)
	local activate=M.effect(c,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN,nil,id,function(_,tp)
		M.search(tp,LOCATION_DECK,function(tc)
			return tc:GetOriginalType()==TYPE_SPELL and Era.IsEraCard(tc)
		end,true)
	end)
	activate:SetCategory(CATEGORY_SEARCH+CATEGORY_TOHAND)
	c:RegisterEffect(activate)

	local exercise=M.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS,EVENT_CHAIN_SOLVED,LOCATION_SZONE,nil,s.exercise)
	exercise:SetCondition(function(_,tp,eg,ep,ev,re)
		return re:IsHasType(EFFECT_TYPE_ACTIVATE) and re:GetHandler():GetOriginalType()==TYPE_SPELL
	end)
	c:RegisterEffect(exercise)

	local search=M.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O,EVENT_PHASE+PHASE_END,LOCATION_SZONE,id+100000,function(_,tp)
		M.search(tp,LOCATION_DECK,Era.IsEraCard,true)
	end)
	search:SetCategory(CATEGORY_SEARCH+CATEGORY_TOHAND)
	search:SetCondition(function(_,tp) return Duel.GetTurnPlayer()==tp end)
	search:SetCost(s.cost)
	search:SetTarget(function(_,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.IsExistingMatchingCard(function(tc)
			return Era.IsEraCard(tc) and tc:IsAbleToHand()
		end,tp,LOCATION_DECK,0,1,nil) end
		Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
	end)
	c:RegisterEffect(search)
end

function s.exercise(e,tp)
	local p=1-tp
	local stamina=EraDuelistMaxStamina or {}
	if Era.DuelistCode(p)<=0 then
		Duel.Damage(p,math.min(2000,((stamina[tp] or 0)//200)*5),REASON_EFFECT)
		return
	end
	local intensity=(stamina[p] or 0)//200
	intensity=intensity<10 and 10 or intensity*10
	local room,channel=M.has(tp,79608),M.has(tp,79695)
	if room and channel then intensity=intensity*20 end
	Era.Trigger(e:GetHandler(),room and "room" or "squat",nil,intensity+(channel and 0x10000 or 0))
	Duel.Damage(p,math.min(2000,math.max(200,intensity//2)),REASON_EFFECT)
end

function s.costfilter(tc)
	return tc:IsFaceup() and tc:GetOriginalType()&TYPE_MONSTER~=0
		and Era.IsEraCard(tc) and tc:IsAbleToGraveAsCost()
end

function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.costfilter,tp,LOCATION_SZONE,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local g=Duel.SelectMatchingCard(tp,s.costfilter,tp,LOCATION_SZONE,0,1,1,nil)
	Duel.SendtoGrave(g,REASON_COST)
end
