--39605 パラサイト・アドバンス (Parasite Advance)
local s,id=GetID()
function s.initial_effect(c)
	--① Cannot be Tributed for a Tribute Summon or used as Fusion/Synchro/Xyz/Link material
	local lockCodes={
		EFFECT_UNRELEASABLE_SUM,
		EFFECT_CANNOT_BE_FUSION_MATERIAL,
		EFFECT_CANNOT_BE_SYNCHRO_MATERIAL,
		EFFECT_CANNOT_BE_XYZ_MATERIAL,
		EFFECT_CANNOT_BE_LINK_MATERIAL
	}
	for _,code in ipairs(lockCodes) do
		local el=Effect.CreateEffect(c)
		el:SetType(EFFECT_TYPE_SINGLE)
		el:SetProperty(EFFECT_FLAG_SINGLE_RANGE+EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
		el:SetRange(LOCATION_MZONE)
		el:SetCode(code)
		el:SetValue(1)
		c:RegisterEffect(el)
	end
	--② Special Summon from hand or GY during your Main Phase
	local e2=Effect.CreateEffect(c)
	e2:SetDescription(aux.Stringid(id,0))
	e2:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetRange(LOCATION_HAND+LOCATION_GRAVE)
	e2:SetCountLimit(1,id)
	e2:SetTarget(s.sptg)
	e2:SetOperation(s.spop)
	c:RegisterEffect(e2)
	--③ Main Phase Quick Effect: Tribute self, Normal Summon 1 Lv5+ Female monster without Tributing, then equip self from GY to it
	local proc=Effect.CreateEffect(c)
	proc:SetType(EFFECT_TYPE_SINGLE)
	proc:SetCode(EFFECT_SUMMON_PROC)
	proc:SetCondition(function(e,tc,min)
		return not tc or (min==0 and Duel.GetMZoneCount(tc:GetControler(),c)>0)
	end)
	local e3=Effect.CreateEffect(c)
	e3:SetDescription(aux.Stringid(id,1))
	e3:SetCategory(CATEGORY_RELEASE+CATEGORY_SUMMON+CATEGORY_EQUIP)
	e3:SetType(EFFECT_TYPE_QUICK_O)
	e3:SetCode(EVENT_FREE_CHAIN)
	e3:SetRange(LOCATION_MZONE)
	e3:SetHintTiming(0,TIMING_MAIN_END)
	e3:SetCountLimit(1,id+100000)
	e3:SetLabelObject(proc)
	e3:SetCondition(s.advcon)
	e3:SetTarget(s.advtg)
	e3:SetOperation(s.advop)
	c:RegisterEffect(e3)
	--End Phase reaction while equipped in S/T Zone
	local er=Effect.CreateEffect(c)
	er:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	er:SetCode(EVENT_PHASE+PHASE_END)
	er:SetRange(LOCATION_SZONE)
	er:SetCountLimit(1)
	er:SetCondition(s.reactcon)
	er:SetOperation(s.reactop)
	c:RegisterEffect(er)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
		and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) then
		Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)
	end
end
function s.advcon(e,tp,eg,ep,ev,re,r,rp)
	local ph=Duel.GetCurrentPhase()
	return ph==PHASE_MAIN1 or ph==PHASE_MAIN2
end
function s.advfilter(c,proc)
	return c:IsLevelAbove(5) and Era.IsFemale(c) and c:IsSummonable(true,proc)
end
function s.advtg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	local proc=e:GetLabelObject()
	if chk==0 then return c:IsReleasableByEffect() and Duel.GetMZoneCount(tp,c)>0
		and Duel.IsExistingMatchingCard(s.advfilter,tp,LOCATION_HAND,0,1,nil,proc) end
	Duel.SetOperationInfo(0,CATEGORY_RELEASE,c,1,0,0)
	Duel.SetOperationInfo(0,CATEGORY_SUMMON,nil,1,tp,LOCATION_HAND)
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,c,1,0,0)
end
function s.advop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local proc=e:GetLabelObject()
	if not c:IsRelateToEffect(e) or Duel.Release(c,REASON_EFFECT)==0 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_SUMMON)
	local tc=Duel.SelectMatchingCard(tp,s.advfilter,tp,LOCATION_HAND,0,1,1,nil,proc):GetFirst()
	if not tc then return end
	local hook=Effect.CreateEffect(c)
	hook:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	hook:SetCode(EVENT_SUMMON_SUCCESS)
	hook:SetReset(RESET_PHASE+PHASE_END)
	hook:SetCondition(function(_,_,eg2) return eg2:IsContains(tc) end)
	hook:SetOperation(function(he,htp)
		he:Reset()
		if c:IsLocation(LOCATION_GRAVE) and tc:IsFaceup() and tc:IsControler(htp)
			and Duel.GetLocationCount(htp,LOCATION_SZONE)>0 then
			s.equip(c,htp,tc)
		end
	end)
	Duel.RegisterEffect(hook,tp)
	Duel.Summon(tp,tc,true,proc)
end
function s.equip(c,tp,tc)
	if not Duel.Equip(tp,c,tc) then return end
	local reset=RESET_EVENT+RESETS_STANDARD
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_EQUIP_LIMIT)
	e1:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	e1:SetValue(function(_,m) return m==tc end)
	e1:SetReset(reset)
	c:RegisterEffect(e1)
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_EQUIP)
	e2:SetCode(EFFECT_UPDATE_ATTACK)
	e2:SetValue(500)
	e2:SetReset(reset)
	c:RegisterEffect(e2)
	local e3=e2:Clone()
	e3:SetCode(EFFECT_UPDATE_DEFENSE)
	e3:SetValue(300)
	c:RegisterEffect(e3)
	local e4=e2:Clone()
	e4:SetCode(EFFECT_ADD_SETCODE)
	e4:SetValue(SET_PARASITE)
	c:RegisterEffect(e4)
	local e5=Effect.CreateEffect(c)
	e5:SetType(EFFECT_TYPE_EQUIP+EFFECT_TYPE_CONTINUOUS)
	e5:SetProperty(EFFECT_FLAG_IGNORE_IMMUNE)
	e5:SetCode(EFFECT_DESTROY_REPLACE)
	e5:SetTarget(s.reptg)
	e5:SetOperation(s.repop)
	e5:SetReset(reset)
	c:RegisterEffect(e5)
	Era.Trigger(c,"equip",tc)
end
function s.reptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsDestructable(e) and not c:IsStatus(STATUS_DESTROY_CONFIRMED) end
	return true
end
function s.repop(e,tp,eg,ep,ev,re,r,rp)
	Duel.Destroy(e:GetHandler(),REASON_EFFECT+REASON_REPLACE)
end
function s.reactcon(e)
	local ec=e:GetHandler():GetEquipTarget()
	return ec and ec:IsFaceup()
end
function s.reactop(e,tp)
	local c=e:GetHandler()
	local ec=c:GetEquipTarget()
	if ec then Era.Trigger(c,"reaction",ec) end
end
