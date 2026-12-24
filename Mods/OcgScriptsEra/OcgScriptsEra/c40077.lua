--惑乱魔シトリス / Wakuranma Pinguicula
local s,id=GetID()
local SET_WAKURANMA=SET_WAKURANMA or 0xe7b
function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddXyzProcedure(c,s.mfilter,4,2,s.ovfilter,aux.Stringid(id,0),99,s.xyzop)
	--① Opponent turn: gain ATK/DEF equal to highest DEF among other own monsters
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetCondition(s.oppcon)
	e1:SetValue(s.defval)
	c:RegisterEffect(e1)
	local e1b=e1:Clone()
	e1b:SetCode(EFFECT_UPDATE_DEFENSE)
	c:RegisterEffect(e1b)
	--② Opponent turn Quick: stamp random marks up to overlay count, apply 4+/8+/12+ tiers
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,1))
	e2:SetCategory(CATEGORY_DISABLE+CATEGORY_POSITION)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_FREE_CHAIN)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,id+100)
	e2:SetHintTiming(0,TIMINGS_CHECK_MONSTER+TIMING_END_PHASE)
	e2:SetCondition(s.coatcon)
	e2:SetTarget(s.coattg)
	e2:SetOperation(s.coatop)
	c:RegisterEffect(e2)
	--③ Own End Phase: stamp bit 11, gain Xyz Materials equal to target's marks, strip opponent Xyz materials
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,2))
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_O)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,id+200)
	e3:SetCondition(s.epcon)
	e3:SetTarget(s.eptg)
	e3:SetOperation(s.epop)
	c:RegisterEffect(e3)
end
function s.mfilter(c)
	return c:IsSetCard(0x108a) or c:IsSetCard(SET_WAKURANMA)
end
function s.ovfilter(c,tp,xyzc)
	return c:IsFaceup() and c:IsSetCard(SET_WAKURANMA)
		and Duel.IsExistingMatchingCard(Era.Wakuranma.Has4Marks,tp,0,LOCATION_MZONE,1,nil)
end
function s.xyzop(e,tp,chk)
	if chk==0 then return Duel.GetFlagEffect(tp,id)==0 end
	Duel.RegisterFlagEffect(tp,id,RESET_PHASE+PHASE_END,0,1)
	return true
end
function s.oppcon(e)
	return Duel.GetTurnPlayer()~=e:GetHandlerPlayer()
end
function s.defval(e,c)
	local tp=c:GetControler()
	local g=Duel.GetMatchingGroup(function(tc) return tc:IsFaceup() and not tc:IsCode(id) and tc:IsDefenseAbove(0) end,tp,LOCATION_MZONE,0,nil)
	local mx=0
	for tc in aux.Next(g) do
		local d=tc:GetDefense()
		if d>mx then mx=d end
	end
	return mx
end
function s.coatcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()~=tp and e:GetHandler():GetOverlayCount()>0
end
function s.coattg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil) end
end
function s.posfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_WAKURANMA) and not c:IsAttackPos()
end
function s.coatop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local mats=c:GetOverlayCount()
	if mats<=0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local tc=Duel.SelectMatchingCard(tp,Card.IsFaceup,tp,0,LOCATION_MZONE,1,1,nil):GetFirst()
	if not tc then return end
	Era.Wakuranma.AddRandom(tc,mats)
	local cnt=Era.Wakuranma.Count(tc)
	local tier=cnt>=12 and 3 or cnt>=8 and 2 or cnt>=4 and 1 or 0
	if Era.Gender(tc)==ERA_GENDER_FEMALE then
		Era.Trigger(c,"coat_f",tc,tier,c,tp)
	elseif Era.HasPenis(tc) then
		Era.Trigger(c,"coat_m",tc,tier,c,tp)
	end
	if cnt>=4 then
		if tc:IsLevelAbove(2) then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_UPDATE_LEVEL)
			e1:SetValue(-cnt)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e1)
		end
		if Duel.IsExistingMatchingCard(s.posfilter,tp,LOCATION_MZONE,0,1,nil)
			and Duel.SelectYesNo(tp,aux.Stringid(id,3)) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_POSCHANGE)
			local pg=Duel.SelectMatchingCard(tp,s.posfilter,tp,LOCATION_MZONE,0,1,1,nil)
			if #pg>0 then Duel.ChangePosition(pg,POS_FACEUP_ATTACK) end
		end
	end
	if cnt>=8 then
		local e2=Effect.CreateEffect(c)
		e2:SetType(EFFECT_TYPE_SINGLE)
		e2:SetCode(EFFECT_CHANGE_RACE)
		e2:SetValue(RACE_PLANT)
		e2:SetReset(RESET_EVENT+RESETS_STANDARD)
		tc:RegisterEffect(e2)
		local e3=Effect.CreateEffect(c)
		e3:SetType(EFFECT_TYPE_SINGLE)
		e3:SetCode(EFFECT_DISABLE)
		e3:SetReset(RESET_EVENT+RESETS_STANDARD)
		tc:RegisterEffect(e3)
		local e4=e3:Clone()
		e4:SetCode(EFFECT_DISABLE_EFFECT)
		tc:RegisterEffect(e4)
	end
	if cnt>=12 then
		local e5=Effect.CreateEffect(c)
		e5:SetType(EFFECT_TYPE_SINGLE)
		e5:SetCode(EFFECT_CHANGE_CODE)
		e5:SetValue(100050)
		e5:SetReset(RESET_EVENT+RESETS_STANDARD)
		tc:RegisterEffect(e5)
		local matcodes={EFFECT_CANNOT_BE_FUSION_MATERIAL,EFFECT_CANNOT_BE_SYNCHRO_MATERIAL,
			EFFECT_CANNOT_BE_XYZ_MATERIAL,EFFECT_CANNOT_BE_LINK_MATERIAL}
		for _,mc in ipairs(matcodes) do
			local em=Effect.CreateEffect(c)
			em:SetType(EFFECT_TYPE_SINGLE)
			em:SetCode(mc)
			em:SetValue(1)
			em:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(em)
		end
	end
end
function s.epcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetTurnPlayer()==tp
end
function s.eptg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil) end
end
function s.epop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not c:IsFaceup() then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	local tc=Duel.SelectMatchingCard(tp,Card.IsFaceup,tp,0,LOCATION_MZONE,1,1,nil):GetFirst()
	if not tc then return end
	Era.Wakuranma.AddBit(tc,11)
	local cnt=Era.Wakuranma.Count(tc)
	if cnt>0 then
		Era.AddXyzMaterial(c,tp,cnt)
	end
	if Era.Gender(tc)==ERA_GENDER_FEMALE then
		Era.Trigger(c,"harvest_f",tc,0,c,tp)
	elseif Era.HasPenis(tc) then
		Era.Trigger(c,"harvest_m",tc,0,c,tp)
	end
	if tc:IsType(TYPE_XYZ) and tc:GetOverlayCount()>0 then
		tc:RemoveOverlayCard(tp,tc:GetOverlayCount(),tc:GetOverlayCount(),REASON_EFFECT)
	end
end
