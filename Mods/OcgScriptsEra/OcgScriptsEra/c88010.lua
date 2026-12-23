local s,id=GetID()
local X=Era.Eyes
local zones=LOCATION_EXTRA+LOCATION_DECK+LOCATION_HAND+LOCATION_GRAVE
function s.continuous(tc)
	return tc:IsFaceup() and tc:IsSetCard(SET_MILLENNIUM_OCG) and tc:IsType(TYPE_SPELL) and tc:IsType(TYPE_CONTINUOUS)
end
function s.valid(e,tp) return Era.DuelistCode(1-tp)>0 end
function s.victim(tc,e,tp)
	return X.female(tc) and tc:IsCanBeSpecialSummoned(e,0,tp,true,true,POS_FACEUP_ATTACK,1-tp)
end
function s.apply(c,tp,code)
	local function same(_,tc) return tc:GetOriginalCode()==code end
	for _,effect in ipairs({EFFECT_DISABLE,EFFECT_DISABLE_EFFECT,EFFECT_UNRELEASABLE_SUM,EFFECT_CANNOT_BE_FUSION_MATERIAL,
		EFFECT_CANNOT_BE_SYNCHRO_MATERIAL,EFFECT_CANNOT_BE_XYZ_MATERIAL,EFFECT_CANNOT_BE_LINK_MATERIAL,
		EFFECT_CANNOT_BE_RITUAL_MATERIAL,EFFECT_ERA_AROUSED,EFFECT_CANNOT_ATTACK}) do
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_FIELD)
		e:SetCode(effect)
		e:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
		e:SetTarget(same)
		e:SetValue(1)
		Duel.RegisterEffect(e,tp)
	end
end
function s.initial_effect(c)
	X.trap(c)
	X.effect(c,EFFECT_TYPE_ACTIVATE,nil,EVENT_FREE_CHAIN,0,function(e,tp)
		if not s.valid(e,tp) or Duel.GetLocationCount(1-tp,LOCATION_MZONE)<=0 then return end
		local tc
		local isDuelist=not Duel.IsExistingMatchingCard(s.victim,tp,0,zones,1,nil,e,tp) or Duel.SelectYesNo(tp,aux.Stringid(id,0))
		if isDuelist then
			tc=Duel.CreateToken(1-tp,Era.DuelistCode(1-tp))
		else tc=X.pick(tp,s.victim,0,zones,HINTMSG_SPSUMMON,e,tp) end
		if tc and Duel.SpecialSummon(tc,0,tp,1-tp,true,true,POS_FACEUP_ATTACK)>0 then
			s.apply(c,tp,tc:GetOriginalCode())
			-- JP 88010 L202-206 & L327-334: SEXTEXT_88010_2_1 + 催眠晒しもの belong to Effect 1 summon/emblem, not Effect 2 reveal.
			X.scene(c,"expose",tc,isDuelist and 1 or 0)
		end
	end,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(s.continuous,tp,LOCATION_SZONE,0,1,nil) end
	end,s.valid)
	X.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O,LOCATION_GRAVE,EVENT_PHASE+PHASE_END,1,function(e,tp)
		if not s.valid(e,tp) then return end
		X.scene(c,"reveal")
		local g=Duel.GetFieldGroup(tp,0,LOCATION_HAND)
		g:Merge(Duel.GetMatchingGroup(Card.IsFacedown,tp,0,LOCATION_ONFIELD,nil))
		if #g>0 then Duel.ConfirmCards(tp,g) end
		if Duel.GetFieldGroupCount(tp,0,LOCATION_HAND)>0 then Duel.ShuffleHand(1-tp) end
	end,nil,function(e,tp)
		return s.valid(e,tp) and X.has(tp,88008,LOCATION_SZONE) and (Duel.GetFieldGroupCount(tp,0,LOCATION_HAND)>0
			or Duel.IsExistingMatchingCard(Card.IsFacedown,tp,0,LOCATION_ONFIELD,1,nil))
	end,X.returnCost)
end
