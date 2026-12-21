local s,id=GetID()
local X=Era.Eyes
function s.magic(tc) return tc:IsRace(X.magic) end
function s.mat(tc,fc)
	return tc:GetOriginalType()&TYPE_MONSTER~=0 and tc:IsAbleToGraveAsCost() and tc:IsCanBeFusionMaterial(fc,SUMMON_TYPE_SPECIAL)
end
function s.pair(g,tp,fc)
	local a,b=g:GetFirst(),g:GetNext()
	return ((a:GetOwner()~=tp and b:IsRace(RACE_UNCONFIRMED)) or (b:GetOwner()~=tp and a:IsRace(RACE_UNCONFIRMED)))
		and Duel.GetLocationCountFromEx(tp,tp,g,fc)>0
end
function s.gift(tc,e,tp) return tc:IsType(TYPE_MONSTER) and tc:IsCanBeSpecialSummoned(e,0,tp,false,false,POS_FACEUP_ATTACK,1-tp) end
function s.search(tc) return tc:IsFaceupEx() and tc:IsSetCard(SET_RELINQUISHED) and tc:IsAbleToHand() end
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddFusionProcMix(c,false,true,s.magic,s.magic)
	local proc=Effect.CreateEffect(c)
	proc:SetType(EFFECT_TYPE_FIELD)
	proc:SetCode(EFFECT_SPSUMMON_PROC)
	proc:SetRange(LOCATION_EXTRA)
	proc:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	proc:SetCondition(function(_,fc)
		if not fc then return true end
		local tp=fc:GetControler()
		return Duel.GetMatchingGroup(s.mat,tp,LOCATION_ONFIELD,0,nil,fc):CheckSubGroup(s.pair,2,2,tp,fc)
	end)
	proc:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk,fc)
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FMATERIAL)
		local g=Duel.GetMatchingGroup(s.mat,tp,LOCATION_ONFIELD,0,nil,fc):SelectSubGroup(tp,s.pair,false,2,2,tp,fc)
		g:KeepAlive()
		e:SetLabelObject(g)
		return true
	end)
	proc:SetOperation(function(e,tp,eg,ep,ev,re,r,rp,fc)
		local g=e:GetLabelObject()
		fc:SetMaterial(g)
		Duel.SendtoGrave(g,REASON_COST+REASON_MATERIAL+REASON_FUSION)
		g:DeleteGroup()
	end)
	c:RegisterEffect(proc)
	local limit=Effect.CreateEffect(c)
	limit:SetType(EFFECT_TYPE_SINGLE)
	limit:SetCode(EFFECT_SPSUMMON_CONDITION)
	limit:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	limit:SetValue(function(e,se,sp,st)
		return not c:IsLocation(LOCATION_EXTRA) or (Duel.GetFlagEffect(sp,id)==0 and (se==proc or aux.fuslimit(e,se,sp,st)))
	end)
	c:RegisterEffect(limit)
	X.effect(c,EFFECT_TYPE_SINGLE+EFFECT_TYPE_CONTINUOUS,nil,EVENT_SPSUMMON_SUCCESS,nil,function(e,tp)
		if c:IsSummonLocation(LOCATION_EXTRA) then Duel.RegisterFlagEffect(tp,id,RESET_PHASE+PHASE_END,0,1) end
	end)
	X.effect(c,EFFECT_TYPE_IGNITION,LOCATION_MZONE,nil,0,function(e,tp)
		local tc=X.pick(tp,s.gift,0,LOCATION_DECK,HINTMSG_SPSUMMON,e,tp)
		if not tc or Duel.SpecialSummon(tc,0,tp,1-tp,false,false,POS_FACEUP_ATTACK)==0 then return end
		X.search(tp,s.search,LOCATION_DECK+LOCATION_REMOVED)
		if X.active(e) then c:RegisterFlagEffect(id,X.reset+RESET_PHASE+PHASE_END,0,1) end
	end,function(e,tp,eg,ep,ev,re,r,rp,chk)
		if chk==0 then return Duel.GetLocationCount(1-tp,LOCATION_MZONE)>0 and Duel.IsExistingMatchingCard(s.gift,tp,0,LOCATION_DECK,1,nil,e,tp)
			and Duel.IsExistingMatchingCard(s.search,tp,LOCATION_DECK+LOCATION_REMOVED,0,1,nil) end
	end)
	X.effect(c,EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F,LOCATION_MZONE,EVENT_PHASE+PHASE_END,1,function(e,tp)
		if not X.active(e) then return end
		local tc=X.pick(tp,X.femaleEquip,LOCATION_EXTRA,LOCATION_EXTRA,HINTMSG_EQUIP)
		if X.attach(tp,tc,c,false) then
			X.change(tc,c,EFFECT_LEAVE_FIELD_REDIRECT,LOCATION_REMOVED)
			X.scene(c,"box",tc)
		end
	end,nil,function(e,tp)
		return c:GetFlagEffect(id)>0 and Duel.GetLocationCount(tp,LOCATION_SZONE)>0
			and Duel.IsExistingMatchingCard(X.femaleEquip,tp,LOCATION_EXTRA,LOCATION_EXTRA,1,nil)
	end)
end
