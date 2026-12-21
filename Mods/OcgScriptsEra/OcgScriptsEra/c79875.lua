-- FAⱤꓤ ⱤꓤELICS
local s,id=GetID()
local R=Era.Rogue
local counter=0x1e40
function s.initial_effect(c)
	c:EnableCounterPermit(counter,LOCATION_FZONE)
	local activate=R.effect(c,EFFECT_TYPE_ACTIVATE,EVENT_FREE_CHAIN)
	activate:SetOperation(function(e)
		if c:IsRelateToEffect(e) then c:AddCounter(counter,2) end
	end)
	c:RegisterEffect(activate)
	local ep=R.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F,EVENT_PHASE+PHASE_END,LOCATION_FZONE,1)
	ep:SetCountLimit(1)
	ep:SetCondition(function(e,tp)
		return Duel.GetTurnPlayer()==tp and Duel.IsExistingMatchingCard(R.unit,tp,LOCATION_MZONE,0,1,nil)
	end)
	ep:SetOperation(function(e,tp)
		if not c:IsRelateToEffect(e) then return end
		local g=Duel.GetMatchingGroup(R.unit,tp,LOCATION_MZONE,0,nil)
		if #g>0 then c:AddCounter(counter,#g) end
		local master=Duel.IsExistingMatchingCard(R.master,tp,LOCATION_MZONE,0,1,nil)
		local remaining=#g
		for tc in aux.Next(g) do
			-- Group metadata is separate from the recovery notification's per-mille value.
			Era.Trigger(c,"feast",tc,(master and 0x10000 or 0)+#g*256+remaining)
			Era.Trigger(c,"relics",tc,math.max(0,tc:GetAttack())//20)
			remaining=remaining-1
		end
	end)
	c:RegisterEffect(ep)
	for mode=0,1 do
		local e=R.effect(c,EFFECT_TYPE_IGNITION,nil,LOCATION_FZONE,mode+2,id+mode*100000)
		e:SetCategory(mode==0 and CATEGORY_SEARCH+CATEGORY_TOHAND or CATEGORY_SPECIAL_SUMMON)
		e:SetCost(function(e,tp,eg,ep,ev,re,r,rp,chk)
			if chk==0 then return c:IsCanRemoveCounter(tp,counter,2,REASON_COST) end
			c:RemoveCounter(tp,counter,2,REASON_COST)
		end)
		if mode==0 then
			e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
				if chk==0 then return Duel.IsExistingMatchingCard(s.search,tp,LOCATION_DECK,0,1,nil) end
				Duel.SetOperationInfo(0,CATEGORY_TOHAND,nil,1,tp,LOCATION_DECK)
			end)
			e:SetOperation(function(e,tp)
				if c:IsRelateToEffect(e) then R.take(tp,Duel.GetMatchingGroup(s.search,tp,LOCATION_DECK,0,nil)) end
			end)
		else
			e:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk)
				if chk==0 then return Duel.IsExistingMatchingCard(R.unit,tp,LOCATION_MZONE,0,1,nil) and R.canBind(e,tp,false) end
				Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,nil,1,tp,LOCATION_EXTRA+LOCATION_GRAVE)
			end)
			e:SetOperation(function(e,tp) if c:IsRelateToEffect(e) then R.bind(e,tp,false) end end)
		end
		c:RegisterEffect(e)
	end
end
function s.search(c) return R.rogue(c) and not c:IsCode(id) and c:IsAbleToHand() end
