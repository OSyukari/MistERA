local s,id=GetID()
local X=Era.Eyes
-- Relinquished Fusion and Millennium-Eyes Illusionist delegate the equip to this card.
function s.can_equip_monster(c)
	return Duel.GetLocationCount(c:GetControler(),LOCATION_SZONE)>0
end
function s.equip_monster(c,tp,tc)
	return X.attach(tp,tc,c,true)
end
function s.victim(tc) return (tc:IsFaceup() or tc:IsLocation(LOCATION_GRAVE)) and tc:IsType(TYPE_EFFECT) and not tc:IsForbidden() end
function s.same(e,tc)
	local c=e:GetHandler()
	return c:GetEquipGroup():IsExists(function(eq) return X.absorbed(eq,c) and eq:GetOriginalCode()==tc:GetOriginalCode() end,1,nil)
end
function s.replace(tc,c,eg) return X.absorbed(tc,c) and tc:IsAbleToRemove() and not eg:IsContains(tc) end
function s.initial_effect(c)
	c:EnableReviveLimit()
	c:EnableCounterPermit(X.counter,LOCATION_MZONE)
	aux.AddFusionProcCodeFun(c,64631466,aux.FilterBoolFunction(Card.IsFusionType,TYPE_EFFECT),1,true,true)
	local e=X.effect(c,EFFECT_TYPE_QUICK_O,LOCATION_MZONE,EVENT_CHAINING,nil,function(e,tp,eg,ep,ev,re)
		local tc=Duel.GetFirstTarget()
		if not tc or not tc:IsRelateToEffect(e) or not X.active(e) or not s.equip_monster(c,tp,tc) then return end
		if tc:GetOriginalCode()==re:GetHandler():GetOriginalCode() then Duel.NegateEffect(ev) end
		if Era.IsFemale(tc) then X.scene(c,"absorb",tc) end
	end,function(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
		if chkc then return chkc:IsControler(1-tp) and chkc:IsLocation(LOCATION_MZONE+LOCATION_GRAVE) and s.victim(chkc) end
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_SZONE)>0 and Duel.IsExistingTarget(s.victim,tp,0,LOCATION_MZONE+LOCATION_GRAVE,1,nil) end
		Duel.SelectTarget(tp,s.victim,tp,0,LOCATION_MZONE+LOCATION_GRAVE,1,1,nil)
	end,function(e,tp,eg,ep,ev,re,r,rp) return tp~=rp and re:IsActiveType(TYPE_MONSTER) end)
	e:SetCountLimit(1)
	e:SetProperty(EFFECT_FLAG_CARD_TARGET)
	X.suppress(c,s.same)
	X.replace(c,s.replace,function(c,tp,tc)
		c:AddCounter(X.counter,1)
		if Era.IsFemale(tc) then X.scene(c,"shield",tc) end
	end)
	X.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O,LOCATION_MZONE,EVENT_PHASE+PHASE_END,nil,function(e,tp)
		if not X.active(e) then return end
		local g=X.equips(c)
		if #g>0 then Duel.Remove(g,POS_FACEUP,REASON_EFFECT) end
		X.scene(c,"awaken",c)
		Duel.Vanish(c,REASON_RULE)
		if Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
			local princess=Duel.CreateToken(tp,188005)
			if Duel.SpecialSummon(princess,0,tp,tp,true,true,POS_FACEUP_ATTACK)>0 then princess:CompleteProcedure() end
		end
	end,nil,nil,function(e,tp,eg,ep,ev,re,r,rp,chk)
		local n=c:GetCounter(X.counter)
		if chk==0 then return n>=4 and c:IsCanRemoveCounter(tp,X.counter,n,REASON_COST) end
		c:RemoveCounter(tp,X.counter,n,REASON_COST)
	end):SetCountLimit(1)
end
