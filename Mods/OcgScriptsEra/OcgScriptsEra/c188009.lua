local s,id=GetID()
local X=Era.Eyes
local pool={79840,79841,79842,79843,79844,79845,79846,79847,79848,79849,79852,79853,79854,79855,79856,79857,79858,79859,79885}
function s.valid(e,tp) return tp~=(EraMasterPlayer or 0) and Era.DuelistCode(tp)>0 end
function s.search(tc) return X.female(tc) and tc:IsAbleToHand() end
function s.initial_effect(c)
	for _,code in ipairs({EFFECT_CANNOT_SUMMON,EFFECT_CANNOT_MSET}) do
		local e=Effect.CreateEffect(c)
		e:SetType(EFFECT_TYPE_SINGLE)
		e:SetCode(code)
		e:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
		c:RegisterEffect(e)
	end
	X.effect(c,EFFECT_TYPE_IGNITION,LOCATION_HAND,nil,0,function(e,tp)
		if not s.valid(e,tp) or not c:IsRelateToEffect(e) or Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)==0 then return end
		Era.MC.create(tp,LOCATION_HAND,2,pool)
		Era.Trigger(c,"generate",c)
	end,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
			and Duel.IsExistingMatchingCard(X.face,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil,88005) end
	end,s.valid)
	X.effect(c,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F,nil,EVENT_SPSUMMON_SUCCESS,1,function(e,tp)
		if not s.valid(e,tp) then return end
		Era.Trigger(c,"service",c)
		if Duel.IsExistingMatchingCard(s.search,tp,LOCATION_DECK,0,1,nil) and Duel.SelectYesNo(tp,aux.Stringid(id,1)) then
			X.search(tp,s.search,LOCATION_DECK)
		end
	end,nil,s.valid)
	X.effect(c,EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_F,nil,EVENT_BE_BATTLE_TARGET,nil,function(e,tp)
		if s.valid(e,tp) then Era.Trigger(c,"defend",c) Duel.NegateAttack() end
	end,nil,s.valid)
end
